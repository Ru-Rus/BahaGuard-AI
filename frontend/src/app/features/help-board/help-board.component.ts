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
import { HelpRequest } from '../../core/models/flood-report.model';
import { FloodApiService } from '../../core/services/flood-api.service';
import { SignalRService } from '../../core/services/signalr.service';

@Component({
  selector: 'app-help-board',
  standalone: true,
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="min-h-screen bg-slate-950 text-slate-100 flex flex-col">
      <header class="border-b border-slate-800 bg-slate-900/90 backdrop-blur px-4 py-3 flex items-center justify-between gap-3">
        <div class="flex items-center gap-3">
          <a routerLink="/" class="px-3 py-1.5 rounded-lg bg-slate-800 hover:bg-slate-700 text-xs font-semibold text-slate-200 border border-slate-700">
            ← Live Map
          </a>
          <div>
            <h1 class="text-base sm:text-lg font-extrabold tracking-tight text-white">🤝 Community Relief &amp; Rescue Board</h1>
            <p class="text-[11px] text-slate-400">Coordinate rescue needs, supplies, open shelters, and verified relief drives (auto-expires in 24h)</p>
          </div>
        </div>
        <button
          type="button"
          (click)="loadRequests()"
          class="px-3 py-1.5 rounded-lg bg-slate-800 hover:bg-slate-700 text-xs font-semibold text-cyan-300 border border-slate-700"
        >
          🔄 Refresh
        </button>
      </header>

      <main class="flex-1 max-w-6xl w-full mx-auto p-4 grid grid-cols-1 lg:grid-cols-12 gap-5">
        <!-- Submit Form -->
        <section class="lg:col-span-4">
          <div class="rounded-2xl bg-slate-900 border border-slate-800 p-4 space-y-3 text-xs">
            <h2 class="text-sm font-bold text-white">📢 Post a Request or Offer</h2>
            <p class="text-[11px] text-slate-400">For life-threatening emergencies, call <b>911</b> or <b>Red Cross 143</b> first.</p>

            <div>
              <label class="font-semibold text-slate-300 block mb-1">Category</label>
              <select
                [value]="category()"
                (change)="category.set($any($event.target).value)"
                class="w-full px-3 py-2 rounded-xl bg-slate-950 border border-slate-700 text-white"
              >
                <option value="Needs Rescue">🆘 Needs Rescue</option>
                <option value="Needs Supplies">📦 Needs Supplies</option>
                <option value="Offering Shelter">🏠 Offering Shelter</option>
                <option value="Relief Drive">❤️ Relief Drive</option>
              </select>
            </div>

            <div>
              <label class="font-semibold text-slate-300 block mb-1">Urgency</label>
              <select
                [value]="urgency()"
                (change)="urgency.set($any($event.target).value)"
                class="w-full px-3 py-2 rounded-xl bg-slate-950 border border-slate-700 text-white"
              >
                <option value="Critical">🔴 Critical (Immediate)</option>
                <option value="High">🟠 High</option>
                <option value="Normal">🟢 Normal</option>
              </select>
            </div>

            <input
              type="text"
              [value]="title()"
              (input)="title.set($any($event.target).value)"
              placeholder="Short title (e.g. Dry hall open for 15 families)"
              class="w-full px-3 py-2 rounded-xl bg-slate-950 border border-slate-700 text-white placeholder-slate-500"
            />

            <input
              type="text"
              [value]="city()"
              (input)="city.set($any($event.target).value)"
              placeholder="City / Barangay (e.g. Marikina City, Brgy. Tumana)"
              class="w-full px-3 py-2 rounded-xl bg-slate-950 border border-slate-700 text-white placeholder-slate-500"
            />

            <textarea
              rows="3"
              [value]="details()"
              (input)="details.set($any($event.target).value)"
              placeholder="Specific details (number of people, landmark, needed items...)"
              class="w-full px-3 py-2 rounded-xl bg-slate-950 border border-slate-700 text-white placeholder-slate-500"
            ></textarea>

            <input
              type="text"
              [value]="contactInfo()"
              (input)="contactInfo.set($any($event.target).value)"
              placeholder="Contact / FB / Barangay desk (optional)"
              class="w-full px-3 py-2 rounded-xl bg-slate-950 border border-slate-700 text-white placeholder-slate-500"
            />

            <button
              type="button"
              (click)="submit()"
              [disabled]="isSubmitting() || !title().trim() || !details().trim() || !city().trim()"
              class="w-full py-2.5 rounded-xl bg-cyan-600 hover:bg-cyan-500 disabled:opacity-50 text-white font-bold"
            >
              {{ isSubmitting() ? 'Posting...' : '📤 Post to Community Board' }}
            </button>

            @if (feedback()) {
              <div class="p-2.5 rounded-xl bg-slate-950 border border-cyan-600/50 text-cyan-200 text-[11px]">
                {{ feedback() }}
              </div>
            }
          </div>
        </section>

        <!-- Active Board -->
        <section class="lg:col-span-8 space-y-3">
          <div class="flex flex-wrap items-center gap-1.5">
            @for (cat of filterCategories; track cat) {
              <button
                type="button"
                (click)="selectedFilter.set(cat); loadRequests()"
                [class]="selectedFilter() === cat ? 'bg-cyan-600 text-white border-cyan-400' : 'bg-slate-900 text-slate-300 border-slate-800'"
                class="px-3 py-1.5 rounded-full text-xs font-bold border"
              >
                {{ cat }}
              </button>
            }
          </div>

          @if (requests().length === 0) {
            <div class="rounded-2xl bg-slate-900 border border-slate-800 p-8 text-center text-xs text-slate-400">
              No active community posts in this category right now.
            </div>
          } @else {
            <div class="space-y-3">
              @for (item of requests(); track item.id) {
                <article class="rounded-2xl bg-slate-900 border border-slate-800 p-4 space-y-2 text-xs">
                  <div class="flex items-start justify-between gap-2">
                    <div class="space-y-0.5">
                      <div class="flex items-center gap-2 flex-wrap">
                        <span class="px-2 py-0.5 rounded-full bg-slate-800 text-cyan-300 font-bold text-[10px]">
                          {{ item.category }}
                        </span>
                        <span
                          class="px-2 py-0.5 rounded-full font-bold text-[10px]"
                          [class.bg-rose-600]="item.urgency === 'Critical'"
                          [class.bg-amber-600]="item.urgency === 'High'"
                          [class.bg-emerald-700]="item.urgency === 'Normal'"
                        >
                          {{ item.urgency }}
                        </span>
                        <span class="text-slate-400 font-semibold">📍 {{ item.city }}</span>
                      </div>
                      <h3 class="text-sm font-extrabold text-white">{{ item.title }}</h3>
                    </div>
                    <button
                      type="button"
                      (click)="markResolved(item.id)"
                      class="px-2.5 py-1 rounded-lg bg-emerald-800/80 hover:bg-emerald-700 text-[11px] font-bold text-emerald-100 whitespace-nowrap"
                    >
                      ✅ Mark Resolved
                    </button>
                  </div>
                  <p class="text-slate-300">{{ item.details }}</p>
                  @if (item.contactInfo) {
                    <div class="text-[11px] text-cyan-300 font-semibold">📞 Contact: {{ item.contactInfo }}</div>
                  }
                </article>
              }
            </div>
          }
        </section>
      </main>
    </div>
  `
})
export class HelpBoardComponent implements OnInit {
  private readonly apiService = inject(FloodApiService);
  private readonly signalrService = inject(SignalRService);
  private readonly destroyRef = inject(DestroyRef);

  public readonly filterCategories = ['All', 'Needs Rescue', 'Needs Supplies', 'Offering Shelter', 'Relief Drive'];
  public readonly selectedFilter = signal('All');
  public readonly requests = signal<HelpRequest[]>([]);

  public readonly category = signal('Needs Supplies');
  public readonly urgency = signal<'Critical' | 'High' | 'Normal'>('High');
  public readonly title = signal('');
  public readonly city = signal('');
  public readonly details = signal('');
  public readonly contactInfo = signal('');
  public readonly isSubmitting = signal(false);
  public readonly feedback = signal<string | null>(null);

  ngOnInit(): void {
    this.loadRequests();
    this.signalrService.helpBoardUpdate$
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((entry) => {
        if (entry.status !== 'Active') {
          this.requests.update((list) => list.filter((r) => r.id !== entry.id));
          return;
        }
        const activeFilter = this.selectedFilter();
        if (activeFilter !== 'All' && entry.category !== activeFilter) {
          return;
        }
        this.requests.update((list) => {
          if (list.some((r) => r.id === entry.id)) return list;
          return [entry, ...list];
        });
      });
  }

  public loadRequests(): void {
    this.apiService
      .getHelpBoard(this.selectedFilter())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (list) => this.requests.set(list),
        error: () => this.requests.set([])
      });
  }

  public submit(): void {
    this.isSubmitting.set(true);
    this.feedback.set(null);

    this.apiService
      .createHelpRequest({
        category: this.category(),
        urgency: this.urgency(),
        title: this.title().trim(),
        city: this.city().trim(),
        details: this.details().trim(),
        contactInfo: this.contactInfo().trim() || undefined
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (created) => {
          this.requests.update((list) => [created, ...list]);
          this.title.set('');
          this.details.set('');
          this.contactInfo.set('');
          this.isSubmitting.set(false);
          this.feedback.set('✅ Posted to the community relief board.');
        },
        error: () => {
          this.isSubmitting.set(false);
          this.feedback.set('Could not submit post right now. Please try again.');
        }
      });
  }

  public markResolved(id: string): void {
    this.apiService
      .resolveHelpRequest(id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => this.requests.update((list) => list.filter((r) => r.id !== id))
      });
  }
}
