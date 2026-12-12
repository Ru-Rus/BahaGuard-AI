import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  HostListener,
  inject,
  OnInit,
  signal,
  viewChild
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import * as L from 'leaflet';
import { MarkerClusterGroup } from 'leaflet.markercluster';
import { EvacuationCenter, FloodReport, HazardType, IncidentSummary, LocationSearchResult, OfficialAdvisory, RegionalWeather, SeismicEvent, SourceTier, TrustedSource, VehicleType, WatchedPlace } from '../../core/models/flood-report.model';
import { FloodApiService } from '../../core/services/flood-api.service';
import { GeolocationService, LandmarkPreset } from '../../core/services/geolocation.service';
import { SignalRService } from '../../core/services/signalr.service';
import { WatchlistService } from '../../core/services/watchlist.service';
import { I18nService } from '../../core/services/i18n.service';
import { DepthIndicatorComponent } from '../../shared/components/depth-indicator.component';
import { PassabilityBadgeComponent } from '../../shared/components/passability-badge.component';
import { ReportIncidentComponent } from '../report-incident/report-incident.component';
import { ActivatedRoute, RouterLink } from '@angular/router';

@Component({
  selector: 'app-live-map',
  standalone: true,
  imports: [
    DepthIndicatorComponent,
    PassabilityBadgeComponent,
    ReportIncidentComponent,
    RouterLink
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="relative w-full h-[100dvh] overflow-hidden bg-slate-950 font-sans text-slate-100 flex flex-col">
      <!-- Top Navigation & Live Header (hidden in ?embed=1 iframe mode) -->
      @if (!isEmbedMode()) {
      <header class="absolute top-0 left-0 right-0 z-30 flex items-center justify-between px-3 sm:px-4 py-2.5 sm:py-3 bg-slate-900/90 backdrop-blur-md border-b border-slate-800 shadow-xl">
        <div class="flex items-center gap-2.5 sm:gap-3">
          <div class="w-9 h-9 sm:w-10 sm:h-10 rounded-xl bg-gradient-to-tr from-cyan-600 to-blue-500 flex items-center justify-center shadow-lg shadow-cyan-500/20 flex-shrink-0">
            <span class="text-xl sm:text-2xl">🌊</span>
          </div>
          <div>
            <div class="flex items-center gap-1.5 sm:gap-2">
              <h1 class="font-extrabold text-base sm:text-lg text-white tracking-tight">BahaGuard AI</h1>
              <span class="px-1.5 py-0.5 text-[9px] sm:text-[10px] font-bold uppercase rounded bg-cyan-500/20 text-cyan-400 border border-cyan-500/30">
                <span class="sm:hidden">PH</span>
                <span class="hidden sm:inline">Philippines</span>
              </span>
            </div>
            <p class="hidden sm:block text-xs text-slate-400">{{ i18n.t('subtitle') }}</p>
          </div>
        </div>

        <!-- Real-Time SignalR Status Indicator -->
        <div class="hidden xl:flex items-center gap-4 text-xs font-medium">
          <div class="flex items-center gap-2 px-3 py-1.5 rounded-full bg-slate-800/80 border border-slate-700">
            <span
              class="w-2.5 h-2.5 rounded-full"
              [class]="signalrService.isConnected() ? 'bg-emerald-400 animate-pulse' : 'bg-amber-400'"
            ></span>
            <span class="text-slate-300">
              {{ signalrService.isConnected() ? 'Live SignalR Connected' : 'Connecting to Alerts...' }}
            </span>
          </div>
        </div>

        <!-- Action Buttons: Alerts, Feed, Hotlines, Sync, Audit & Report -->
        <div class="flex items-center gap-1.5 sm:gap-2">
          <!-- Mobile SignalR Dot -->
          <div class="xl:hidden flex items-center pr-0.5" title="SignalR live alert stream">
            <span
              class="w-2.5 h-2.5 rounded-full"
              [class]="signalrService.isConnected() ? 'bg-emerald-400 animate-pulse' : 'bg-amber-400'"
            ></span>
          </div>

          <!-- Browser Notification Alerts Toggle -->
          <button
            (click)="toggleBrowserNotifications()"
            [title]="notificationsEnabled() ? 'Disable live browser alerts' : 'Enable live browser alerts for trending & official hazards'"
            [class]="notificationsEnabled()
              ? 'bg-emerald-500/20 text-emerald-300 border-emerald-500/40'
              : 'bg-slate-800/80 hover:bg-slate-700 text-slate-300 border-slate-700/80'"
            class="flex items-center gap-1 px-2.5 py-1.5 sm:py-2 rounded-xl font-semibold text-xs border transition shadow-sm active:scale-95"
          >
            <span>{{ notificationsEnabled() ? '🔔' : '🔕' }}</span>
            <span class="hidden lg:inline">{{ notificationsEnabled() ? 'Alerts On' : 'Alerts' }}</span>
          </button>

          <!-- Live Verified Feed & Sources Drawer Button -->
          <button
            (click)="openFeedDrawer()"
            title="Live Verified Alerts & Accredited Sources"
            class="flex items-center gap-1 px-2.5 py-1.5 sm:py-2 rounded-xl bg-slate-800/80 hover:bg-slate-700 text-cyan-300 font-semibold text-xs border border-cyan-500/35 transition shadow-sm active:scale-95"
          >
            <span>📰</span>
            <span class="hidden md:inline">Feed</span>
          </button>

          <!-- Emergency Hotlines Button -->
          <button
            (click)="isHotlinesOpen.set(true)"
            title="Philippine Emergency Hotlines (911, BFP, NDRRMC, MMDA, Red Cross)"
            class="flex items-center gap-1 px-2.5 py-1.5 sm:py-2 rounded-xl bg-rose-500/15 hover:bg-rose-500/25 text-rose-300 font-semibold text-xs border border-rose-500/35 transition shadow-sm active:scale-95"
          >
            <span>🚨</span>
            <span class="hidden lg:inline">Hotlines</span>
          </button>

          <!-- Family Safety Check-In / SOS Button -->
          <button
            (click)="openSosModal()"
            title="Share your safety status or SOS location with family"
            class="flex items-center gap-1 px-2.5 py-1.5 sm:py-2 rounded-xl bg-emerald-500/15 hover:bg-emerald-500/25 text-emerald-300 font-semibold text-xs border border-emerald-500/35 transition shadow-sm active:scale-95"
          >
            <span>🆘</span>
            <span class="hidden lg:inline">Check-In</span>
          </button>

          <!-- Mobile-First Tools & Layers Drawer Button -->
          <button
            (click)="isToolsMenuOpen.set(true)"
            title="Map Layers (Radar, Shelters, Quakes), Safe Route, Analytics, Watchlist & Go-Bag"
            class="flex items-center gap-1.5 px-2.5 sm:px-3 py-1.5 sm:py-2 rounded-xl bg-slate-800/90 hover:bg-slate-700 text-slate-100 font-semibold text-xs border border-slate-600/80 transition shadow-sm active:scale-95"
          >
            <span>☰</span>
            <span class="hidden sm:inline">Tools</span>
          </button>

          <!-- Desktop Report Incident Button -->
          <button
            (click)="isReportModalOpen.set(true)"
            class="hidden sm:flex items-center gap-2 px-3.5 py-2 rounded-xl bg-gradient-to-r from-cyan-500 to-blue-600 hover:from-cyan-400 hover:to-blue-500 text-white font-bold text-xs sm:text-sm shadow-lg shadow-cyan-500/25 transition active:scale-95"
          >
            <span>📸</span>
            <span>{{ i18n.t('reportIncident') }}</span>
          </button>
        </div>
      </header>
      } @else {
        <!-- Compact attribution pill for ?embed=1 iframe mode -->
        <a
          href="/"
          target="_blank"
          rel="noopener"
          class="absolute top-3 left-3 z-30 px-3 py-1.5 rounded-full bg-slate-900/90 border border-cyan-500/40 text-xs font-bold text-cyan-300 shadow-lg"
        >
          🌊 BahaGuard AI Live PH Map ↗
        </a>
      }

      <!-- Offline Mode Indicator Banner -->
      @if (isOffline()) {
        <div class="absolute top-[58px] sm:top-[64px] left-0 right-0 z-30 bg-amber-600/95 text-slate-950 text-xs font-bold px-4 py-1.5 text-center shadow-lg">
          📡 {{ i18n.t('offlineBanner') }}
        </div>
      }

      <!-- Collapsible Official PH Disaster Advisory Ticker -->
      @if (!isEmbedMode() && !advisoryDismissed() && currentAdvisory(); as adv) {
        <div
          role="region"
          aria-label="Official Philippine Disaster Advisory"
          class="hidden sm:flex items-center gap-2 absolute bottom-14 left-14 z-20 max-w-md px-3 py-1.5 rounded-full bg-slate-900/95 backdrop-blur border border-amber-500/40 shadow-xl text-[11px] text-slate-100"
        >
          <span class="px-1.5 py-0.5 rounded-full bg-amber-500/20 text-amber-300 font-extrabold text-[10px] shrink-0">
            🏛️ {{ adv.agency }}
          </span>
          <button
            type="button"
            (click)="openAdvisory(adv)"
            class="truncate text-left hover:text-cyan-300 font-semibold"
            [title]="adv.title"
          >
            {{ adv.title }}
          </button>
          @if (officialAdvisories().length > 1) {
            <button
              type="button"
              (click)="nextAdvisory()"
              aria-label="Next official advisory"
              class="text-slate-400 hover:text-white px-1 font-bold shrink-0"
            >
              ›
            </button>
          }
          <button
            type="button"
            (click)="advisoryDismissed.set(true)"
            aria-label="Dismiss advisory ticker"
            class="text-slate-400 hover:text-white px-0.5 shrink-0"
          >
            ✕
          </button>
        </div>
      }

      <!-- Nationwide Incident Stats Pill Strip (Desktop/Tablet) -->
      @if (incidentSummary(); as stats) {
        <div class="hidden md:flex items-center gap-2 absolute bottom-4 left-14 z-20 px-3 py-1.5 rounded-full bg-slate-900/90 backdrop-blur border border-slate-700/80 shadow-xl text-[11px] font-semibold text-slate-200">
          <span class="text-cyan-400 font-bold">PH Live: {{ stats.totalActive }}</span>
          <span class="text-slate-600">|</span>
          <span>🌊 {{ stats.byHazardType['Flood'] || 0 }}</span>
          <span>🔥 {{ stats.byHazardType['Fire'] || 0 }}</span>
          <span>⛰️ {{ stats.byHazardType['Landslide'] || 0 }}</span>
          <span>🌋 {{ stats.byHazardType['Earthquake'] || 0 }}</span>
          <span>🚧 {{ stats.byHazardType['Roadblock'] || 0 }}</span>
          @if (stats.trendingCount > 0) {
            <span class="px-1.5 py-0.5 rounded-full bg-orange-500/20 text-orange-300 border border-orange-500/40">
              🔥 {{ stats.trendingCount }} Trending
            </span>
          }
        </div>
      }

      <!-- Floating Controls: Nationwide Search, Vehicle Selector & Horizontal Hotspots -->
      <div class="absolute top-14 sm:top-20 left-1/2 -translate-x-1/2 z-20 w-[96%] max-w-xl flex flex-col gap-1.5 items-center pointer-events-none">
        <!-- Nationwide PH Location Search Bar -->
        <div class="relative w-full pointer-events-auto">
          <div class="flex items-center gap-2 px-3 py-1.5 rounded-2xl bg-slate-900/92 backdrop-blur-md border border-slate-700/80 shadow-xl">
            <span class="text-slate-400 text-xs">🔍</span>
            <input
              type="text"
              [value]="searchQuery()"
              (input)="onSearchInput($event)"
              placeholder="Search any PH city, highway, or barangay (e.g. Baguio, Cebu, Davao, Tondo)..."
              class="flex-1 bg-transparent text-xs text-slate-100 placeholder-slate-400 outline-none"
            />
            @if (isSearchingLocation()) {
              <span class="w-3 h-3 border-2 border-cyan-400/30 border-t-cyan-400 rounded-full animate-spin"></span>
            } @else if (searchQuery()) {
              <button
                type="button"
                (click)="clearSearch()"
                class="text-slate-400 hover:text-white text-xs px-1"
                aria-label="Clear search"
              >
                ✕
              </button>
            }
          </div>

          @if (searchResults().length > 0) {
            <div class="absolute left-0 right-0 mt-1 rounded-2xl bg-slate-900/98 backdrop-blur-lg border border-slate-700 shadow-2xl overflow-hidden z-40">
              @for (loc of searchResults(); track loc.displayName + loc.latitude) {
                <button
                  type="button"
                  (click)="selectSearchResult(loc)"
                  class="w-full text-left px-3 py-2 hover:bg-slate-800/90 border-b border-slate-800/80 last:border-b-0 flex items-center justify-between gap-2 transition"
                >
                  <div class="min-w-0">
                    <p class="text-xs font-semibold text-white truncate">{{ loc.displayName }}</p>
                    <p class="text-[10px] text-slate-400 truncate">{{ loc.city }}{{ loc.province ? ', ' + loc.province : '' }}</p>
                  </div>
                  <span class="text-[9px] font-mono uppercase px-1.5 py-0.5 rounded bg-slate-800 text-cyan-400 border border-slate-700 flex-shrink-0">
                    {{ loc.source }}
                  </span>
                </button>
              }
            </div>
          }
        </div>

        <!-- Multi-Hazard Filter Chips -->
        <div class="w-full flex items-center justify-start sm:justify-center gap-1 overflow-x-auto no-scrollbar px-1 pointer-events-auto">
          @for (chip of hazardFilterChips; track chip.value) {
            <button
              (click)="setHazardFilter(chip.value)"
              [class]="selectedHazard() === chip.value
                ? 'bg-cyan-500 text-slate-950 font-bold shadow-md border-cyan-400'
                : 'bg-slate-900/90 text-slate-300 hover:bg-slate-800 border-slate-700/80'"
              class="whitespace-nowrap flex-shrink-0 flex items-center gap-1 px-2.5 py-1 rounded-xl text-[11px] border backdrop-blur-md transition active:scale-95"
            >
              <span>{{ chip.emoji }}</span>
              <span>{{ chip.label }}</span>
            </button>
          }
          <button
            (click)="toggleTrendingOnly()"
            [class]="trendingOnly()
              ? 'bg-orange-500 text-slate-950 font-bold shadow-md border-orange-400'
              : 'bg-slate-900/90 text-orange-300 hover:bg-slate-800 border-orange-500/40'"
            class="whitespace-nowrap flex-shrink-0 flex items-center gap-1 px-2.5 py-1 rounded-xl text-[11px] border backdrop-blur-md transition active:scale-95"
          >
            <span>📈</span>
            <span>Trending</span>
          </button>
        </div>

        <!-- Vehicle Filter Bar (Shown for Flood or All Hazards) -->
        @if (selectedHazard() === 'All' || selectedHazard() === 'Flood') {
          <div class="p-1 sm:p-1.5 rounded-2xl bg-slate-900/90 backdrop-blur-md border border-slate-700/80 shadow-2xl flex items-center justify-between w-full sm:w-auto sm:justify-center gap-1 pointer-events-auto">
            <div class="px-2.5 py-1 text-xs font-semibold text-slate-400 uppercase tracking-wider hidden lg:block">
              Vehicle:
            </div>

            <button
              (click)="setVehicleFilter('All')"
              [class]="selectedVehicle() === 'All'
                ? 'bg-cyan-500 text-slate-950 shadow-md font-bold'
                : 'text-slate-300 hover:bg-slate-800'"
              class="flex-1 sm:flex-none flex items-center justify-center gap-1 px-2.5 sm:px-3 py-1.5 rounded-xl text-xs transition"
            >
              <span>🧭</span>
              <span class="hidden sm:inline">All Vehicles</span>
              <span class="sm:hidden">All</span>
            </button>

            <button
              (click)="setVehicleFilter('Motorcycle')"
              [class]="selectedVehicle() === 'Motorcycle'
                ? 'bg-amber-500 text-slate-950 shadow-md font-bold'
                : 'text-slate-300 hover:bg-slate-800'"
              class="flex-1 sm:flex-none flex items-center justify-center gap-1 px-2.5 sm:px-3 py-1.5 rounded-xl text-xs transition"
            >
              <span>🏍️</span>
              <span class="hidden sm:inline">Motorcycle</span>
              <span class="sm:hidden">Moto</span>
            </button>

            <button
              (click)="setVehicleFilter('Sedan')"
              [class]="selectedVehicle() === 'Sedan'
                ? 'bg-blue-500 text-slate-950 shadow-md font-bold'
                : 'text-slate-300 hover:bg-slate-800'"
              class="flex-1 sm:flex-none flex items-center justify-center gap-1 px-2.5 sm:px-3 py-1.5 rounded-xl text-xs transition"
            >
              <span>🚗</span>
              <span>Sedan</span>
            </button>

            <button
              (click)="setVehicleFilter('Suv')"
              [class]="selectedVehicle() === 'Suv'
                ? 'bg-emerald-500 text-slate-950 shadow-md font-bold'
                : 'text-slate-300 hover:bg-slate-800'"
              class="flex-1 sm:flex-none flex items-center justify-center gap-1 px-2.5 sm:px-3 py-1.5 rounded-xl text-xs transition"
            >
              <span>🚙</span>
              <span class="hidden sm:inline">SUV / Jeep</span>
              <span class="sm:hidden">SUV</span>
            </button>
          </div>
        }

        <!-- Horizontal Hotspots Bar (Touch Friendly on Mobile) -->
        <div class="w-full flex items-center justify-start sm:justify-center gap-1.5 overflow-x-auto no-scrollbar py-1 px-1 pointer-events-auto">
          @for (preset of geoService.presets; track preset.name) {
            <button
              (click)="jumpToPreset(preset)"
              class="whitespace-nowrap flex-shrink-0 px-2.5 py-1 rounded-xl text-[11px] font-medium bg-slate-900/85 hover:bg-cyan-600 hover:text-white backdrop-blur-md border border-slate-700/80 text-slate-300 shadow-md transition active:scale-95"
            >
              {{ preset.name.split(' ')[0] }}
            </button>
          }
        </div>

        <!-- Trending Now Live Hotspots Strip -->
        @if (trendingHotspots().length > 0) {
          <div class="w-full px-1 pointer-events-auto">
            <div class="rounded-2xl bg-slate-900/92 backdrop-blur-md border border-orange-500/40 shadow-xl px-2.5 py-1.5">
              <div class="flex items-center justify-between gap-2 mb-1">
                <div class="flex items-center gap-1.5 text-[11px] font-bold text-orange-400">
                  <span class="w-2 h-2 rounded-full bg-orange-500 animate-ping"></span>
                  <span>🔥 Trending Now ({{ trendingHotspots().length }})</span>
                </div>
                <button
                  (click)="showTrendingPanel.set(!showTrendingPanel())"
                  class="text-[10px] text-slate-400 hover:text-white px-1.5 py-0.5 rounded bg-slate-800/80 transition"
                >
                  {{ showTrendingPanel() ? 'Hide' : 'Show' }}
                </button>
              </div>
              @if (showTrendingPanel()) {
                <div class="flex items-center gap-1.5 overflow-x-auto no-scrollbar pb-0.5">
                  @for (hotspot of trendingHotspots(); track hotspot.id) {
                    <button
                      (click)="focusOnTrendingHotspot(hotspot)"
                      class="whitespace-nowrap flex-shrink-0 flex items-center gap-1.5 px-2.5 py-1 rounded-xl text-[11px] bg-orange-500/10 hover:bg-orange-500/25 border border-orange-500/30 text-slate-100 transition active:scale-95"
                    >
                      <span>{{ getHazardEmoji(hotspot.hazardType) }}</span>
                      <span class="font-semibold max-w-[140px] truncate">{{ hotspot.extractedLocationName }}</span>
                      <span class="text-[10px] text-slate-400">· {{ hotspot.city }}</span>
                      <span class="px-1.5 py-0.5 rounded-md text-[9px] font-bold bg-orange-500/25 text-orange-300">
                        {{ hotspot.corroborationCount ?? 1 }}x
                      </span>
                    </button>
                  }
                </div>
              }
            </div>
          </div>
        }
      </div>

      <!-- Live Map Container -->
      <div #mapContainer class="w-full flex-1 touch-pan-x touch-pan-y"></div>

      <!-- Floating Bottom Action Cluster (Thumb-Zone Navigation for Mobile) -->
      <div class="absolute bottom-5 right-4 z-20 flex flex-col items-end gap-2.5 pointer-events-auto">
        <!-- GPS Re-Center Button -->
        <button
          (click)="recenterToGps()"
          title="Re-center to my location"
          aria-label="Re-center to my location"
          class="w-11 h-11 rounded-2xl bg-slate-900/90 hover:bg-slate-800 text-cyan-400 border border-slate-700 shadow-2xl flex items-center justify-center transition active:scale-95 backdrop-blur-sm"
        >
          <span class="text-xl">📍</span>
        </button>

        <!-- Mobile Legend Toggle Button -->
        <button
          (click)="showMobileLegend.set(!showMobileLegend())"
          title="Toggle Passability Legend"
          aria-label="Toggle Passability Legend"
          class="lg:hidden w-11 h-11 rounded-2xl bg-slate-900/90 hover:bg-slate-800 text-amber-400 border border-slate-700 shadow-2xl flex items-center justify-center transition active:scale-95 backdrop-blur-sm"
        >
          <span class="text-lg">🚦</span>
        </button>

        <!-- Mobile Floating Action Report Button -->
        <button
          (click)="isReportModalOpen.set(true)"
          class="sm:hidden flex items-center gap-2 px-4 py-3 rounded-2xl bg-gradient-to-r from-cyan-500 to-blue-600 hover:from-cyan-400 hover:to-blue-500 text-white font-bold text-xs shadow-2xl shadow-cyan-500/40 active:scale-95 transition"
        >
          <span class="text-base">📸</span>
          <span>Report Flood</span>
        </button>
      </div>

      <!-- Mobile Passability Legend Drawer -->
      @if (showMobileLegend()) {
        <div class="lg:hidden absolute bottom-20 left-4 right-4 z-30 p-4 rounded-2xl bg-slate-900/95 backdrop-blur-lg border border-slate-700 shadow-2xl text-xs animate-in slide-in-from-bottom duration-200">
          <div class="flex items-center justify-between pb-2 border-b border-slate-800">
            <h4 class="font-bold text-white flex items-center gap-1.5">
              <span>🚦</span>
              <span>Passability Legend ({{ selectedVehicle() }})</span>
            </h4>
            <button (click)="showMobileLegend.set(false)" class="text-slate-400 hover:text-white p-1">✕</button>
          </div>
          <div class="mt-2.5 space-y-2">
            <div class="flex items-center gap-2">
              <span class="w-2.5 h-2.5 rounded-full bg-emerald-500"></span>
              <span class="text-slate-200">Safe / Passable for {{ selectedVehicle() }}</span>
            </div>
            <div class="flex items-center gap-2">
              <span class="w-2.5 h-2.5 rounded-full bg-amber-500"></span>
              <span class="text-slate-200">Caution (Tire-deep water level)</span>
            </div>
            <div class="flex items-center gap-2">
              <span class="w-2.5 h-2.5 rounded-full bg-rose-500"></span>
              <span class="text-slate-200">Hazard / Submerged (Impassable)</span>
            </div>
          </div>
        </div>
      }

      <!-- Real-Time Incoming Incident Toast Alert -->
      @if (recentBroadcast(); as liveAlert) {
        <div class="absolute bottom-20 sm:bottom-6 left-3 right-3 sm:left-auto sm:right-6 z-30 sm:max-w-sm p-4 rounded-2xl bg-slate-900/95 backdrop-blur-lg border border-cyan-500/50 shadow-2xl animate-in slide-in-from-bottom-3 duration-200">
          <div class="flex items-start justify-between gap-3">
            <div class="flex items-center gap-2 text-cyan-400 font-bold text-sm">
              <span class="w-2.5 h-2.5 rounded-full bg-cyan-400 animate-ping"></span>
              <span>{{ isOfficial(liveAlert) ? '🚨 Official News Alert!' : 'New Verified Alert!' }}</span>
            </div>
            <button (click)="recentBroadcast.set(null)" class="text-slate-400 hover:text-white text-xs p-1">✕</button>
          </div>
          <p class="mt-1 font-semibold text-white text-sm line-clamp-1">{{ liveAlert.extractedLocationName }}</p>
          <div class="mt-2 space-y-2">
            <div class="flex items-center gap-2">
              <app-depth-indicator [depthCategory]="liveAlert.depthCategory" [inches]="liveAlert.estimatedDepthInches" />
              <button
                (click)="focusOnReport(liveAlert)"
                class="ml-auto text-xs font-semibold text-cyan-400 hover:underline"
              >
                View on Map →
              </button>
            </div>
            <app-passability-badge
              [motorcycle]="liveAlert.passableMotorcycle"
              [sedan]="liveAlert.passableSedan"
              [suv]="liveAlert.passableSuvJeepney"
              [selectedVehicle]="selectedVehicle()"
            />
          </div>
        </div>
      }

      <!-- Desktop Quick Info Floating Card on Left -->
      <div class="hidden lg:block absolute bottom-6 left-6 z-20 w-80 p-4 rounded-2xl bg-slate-900/90 backdrop-blur-md border border-slate-800 shadow-xl text-xs">
        <h3 class="font-bold text-white text-sm mb-1 flex items-center gap-1.5">
          <span>🗺️</span>
          <span>Multi-Hazard &amp; Trust Legend</span>
        </h3>
        <div class="grid grid-cols-2 gap-1.5 mt-2 text-[11px]">
          <div class="flex items-center gap-1.5"><span class="w-2.5 h-2.5 rounded-full bg-cyan-500"></span><span>🌊 Flood (Baha)</span></div>
          <div class="flex items-center gap-1.5"><span class="w-2.5 h-2.5 rounded-full bg-orange-500"></span><span>🔥 Fire (Sunog)</span></div>
          <div class="flex items-center gap-1.5"><span class="w-2.5 h-2.5 rounded-full bg-amber-600"></span><span>⛰️ Landslide</span></div>
          <div class="flex items-center gap-1.5"><span class="w-2.5 h-2.5 rounded-full bg-purple-500"></span><span>🌋 Earthquake</span></div>
          <div class="flex items-center gap-1.5"><span class="w-2.5 h-2.5 rounded-full bg-yellow-500"></span><span>🚧 Roadblock</span></div>
          <div class="flex items-center gap-1.5"><span class="w-2.5 h-2.5 rounded-full ring-2 ring-orange-400 bg-orange-500"></span><span>📈 Trending</span></div>
        </div>
        <div class="mt-2.5 pt-2 border-t border-slate-800 flex items-center justify-between text-[10px] text-slate-400">
          <span>🏛️ Official Agency</span>
          <span>📰 Accredited News</span>
          <span>👥 Citizen</span>
        </div>
      </div>

      <!-- Philippine Emergency Hotlines Modal -->
      @if (isHotlinesOpen()) {
        <div
          class="fixed inset-0 z-50 flex items-end sm:items-center justify-center p-0 sm:p-4 bg-slate-950/80 backdrop-blur-md"
          (click)="isHotlinesOpen.set(false)"
          (keydown.escape)="isHotlinesOpen.set(false)"
          tabindex="-1"
        >
          <div
            class="w-full sm:max-w-md bg-slate-900 border-t sm:border border-slate-700/80 rounded-t-3xl sm:rounded-3xl shadow-2xl overflow-hidden text-slate-100"
            (click)="$event.stopPropagation()"
          >
            <div class="px-5 py-4 bg-gradient-to-r from-rose-950/60 via-slate-900 to-slate-900 border-b border-slate-800 flex items-center justify-between">
              <div class="flex items-center gap-2.5">
                <span class="text-xl">🚨</span>
                <div>
                  <h2 class="text-base font-bold text-white">PH Emergency Hotlines</h2>
                  <p class="text-[11px] text-slate-400">Tap any number to call immediately</p>
                </div>
              </div>
              <button
                type="button"
                (click)="isHotlinesOpen.set(false)"
                class="w-8 h-8 rounded-full bg-slate-800 hover:bg-slate-700 text-slate-400 hover:text-white flex items-center justify-center transition"
                aria-label="Close hotlines"
              >
                ✕
              </button>
            </div>
            <div class="p-4 space-y-2 max-h-[70dvh] overflow-y-auto">
              @for (item of emergencyHotlines; track item.name) {
                <a
                  [href]="'tel:' + item.tel"
                  class="flex items-center justify-between p-3 rounded-2xl bg-slate-950/80 hover:bg-slate-800/80 border border-slate-800 transition active:scale-[0.99]"
                >
                  <div>
                    <div class="text-xs font-bold text-white flex items-center gap-1.5">
                      <span>{{ item.emoji }}</span>
                      <span>{{ item.name }}</span>
                    </div>
                    <p class="text-[11px] text-slate-400 mt-0.5">{{ item.scope }}</p>
                  </div>
                  <span class="px-3 py-1.5 rounded-xl bg-rose-500/20 text-rose-300 border border-rose-500/40 font-mono font-bold text-xs whitespace-nowrap">
                    {{ item.display }}
                  </span>
                </a>
              }
            </div>
          </div>
        </div>
      }

      <!-- Live Verified News & Accredited Sources Slide-Over Drawer -->
      @if (isFeedDrawerOpen()) {
        <div
          class="fixed inset-0 z-50 flex justify-end bg-slate-950/70 backdrop-blur-sm"
          (click)="isFeedDrawerOpen.set(false)"
          (keydown.escape)="isFeedDrawerOpen.set(false)"
          tabindex="-1"
        >
          <aside
            class="w-full max-w-md h-full bg-slate-900 border-l border-slate-800 shadow-2xl flex flex-col text-slate-100"
            (click)="$event.stopPropagation()"
          >
            <div class="px-5 py-4 border-b border-slate-800 flex items-center justify-between">
              <div>
                <h2 class="text-base font-bold text-white flex items-center gap-2">
                  <span>📰</span>
                  <span>Verified Feed &amp; Sources</span>
                </h2>
                <p class="text-[11px] text-slate-400">Official PH agencies &amp; accredited news only</p>
              </div>
              <button
                type="button"
                (click)="isFeedDrawerOpen.set(false)"
                class="w-8 h-8 rounded-full bg-slate-800 hover:bg-slate-700 text-slate-400 hover:text-white flex items-center justify-center transition"
                aria-label="Close feed drawer"
              >
                ✕
              </button>
            </div>

            <!-- Drawer Tabs -->
            <div class="px-4 pt-3 pb-2 flex gap-2 border-b border-slate-800">
              <button
                type="button"
                (click)="feedTab.set('alerts')"
                [class]="feedTab() === 'alerts'
                  ? 'bg-cyan-500 text-slate-950 font-bold'
                  : 'bg-slate-800 text-slate-300 hover:bg-slate-700'"
                class="flex-1 py-1.5 rounded-xl text-xs transition"
              >
                🚨 Live Alerts ({{ officialFeed().length }})
              </button>
              <button
                type="button"
                (click)="feedTab.set('sources')"
                [class]="feedTab() === 'sources'
                  ? 'bg-cyan-500 text-slate-950 font-bold'
                  : 'bg-slate-800 text-slate-300 hover:bg-slate-700'"
                class="flex-1 py-1.5 rounded-xl text-xs transition"
              >
                🏛️ Accredited Sources ({{ trustedSources().length }})
              </button>
            </div>

            @if (feedTab() === 'alerts') {
              <!-- Source Tier Filter Pills -->
              <div class="px-4 py-2 flex items-center gap-1.5 border-b border-slate-800/80">
                <button
                  type="button"
                  (click)="setFeedSourceFilter('All')"
                  [class]="feedSourceFilter() === 'All' ? 'bg-slate-100 text-slate-950 font-bold' : 'bg-slate-800 text-slate-300'"
                  class="px-2.5 py-1 rounded-lg text-[11px] transition"
                >
                  All Verified
                </button>
                <button
                  type="button"
                  (click)="setFeedSourceFilter('OfficialAgency')"
                  [class]="feedSourceFilter() === 'OfficialAgency' ? 'bg-emerald-500 text-slate-950 font-bold' : 'bg-slate-800 text-emerald-300'"
                  class="px-2.5 py-1 rounded-lg text-[11px] transition"
                >
                  🏛️ Official Agency
                </button>
                <button
                  type="button"
                  (click)="setFeedSourceFilter('AccreditedNews')"
                  [class]="feedSourceFilter() === 'AccreditedNews' ? 'bg-cyan-500 text-slate-950 font-bold' : 'bg-slate-800 text-cyan-300'"
                  class="px-2.5 py-1 rounded-lg text-[11px] transition"
                >
                  📰 Accredited News
                </button>
              </div>

              <div class="flex-1 overflow-y-auto p-4 space-y-2.5">
                @if (officialFeed().length === 0) {
                  <div class="text-center py-10 text-xs text-slate-400">
                    No active official alerts loaded yet. Click <b>Sync</b> to fetch the latest accredited PH feeds.
                  </div>
                } @else {
                  @for (alert of officialFeed(); track alert.id) {
                    <button
                      type="button"
                      (click)="jumpToFeedAlert(alert)"
                      class="w-full text-left p-3 rounded-2xl bg-slate-950/80 hover:bg-slate-800/80 border border-slate-800 transition space-y-1.5"
                    >
                      <div class="flex items-center justify-between gap-2">
                        <span class="text-[10px] font-bold uppercase px-2 py-0.5 rounded bg-slate-800 text-cyan-300 border border-slate-700">
                          {{ getHazardEmoji(alert.hazardType) }} {{ alert.hazardType ?? 'Flood' }}
                        </span>
                        @if (alert.isTrending) {
                          <span class="text-[9px] font-extrabold uppercase px-1.5 py-0.5 rounded bg-orange-500/20 text-orange-300 border border-orange-500/40">
                            🔥 Trending · {{ alert.corroborationCount ?? 1 }}x
                          </span>
                        }
                      </div>
                      <p class="text-xs font-bold text-white">{{ alert.extractedLocationName }} · {{ alert.city }}</p>
                      <p class="text-[11px] text-slate-400 line-clamp-2">{{ alert.rawDescription }}</p>
                      <div class="flex items-center justify-between text-[10px] pt-1">
                        <span [class]="alert.sourceTier === 'OfficialAgency' ? 'text-emerald-400 font-semibold' : 'text-cyan-400 font-semibold'">
                          {{ alert.sourceTier === 'OfficialAgency' ? '🏛️' : '📰' }} {{ alert.sourceName || alert.reporterAlias }}
                        </span>
                        <span class="text-slate-500">Fly to pin →</span>
                      </div>
                    </button>
                  }
                }
              </div>
            } @else {
              <div class="flex-1 overflow-y-auto p-4 space-y-2">
                @for (src of trustedSources(); track src.domain) {
                  <div class="p-3 rounded-2xl bg-slate-950/80 border border-slate-800 flex items-center justify-between gap-2">
                    <div class="min-w-0">
                      <p class="text-xs font-bold text-white truncate">{{ src.name }}</p>
                      <p class="text-[10px] text-slate-400 font-mono truncate">{{ src.domain }} · {{ src.category }}</p>
                    </div>
                    <span
                      [class]="src.tier === 'OfficialAgency'
                        ? 'bg-emerald-500/20 text-emerald-300 border-emerald-500/40'
                        : 'bg-cyan-500/20 text-cyan-300 border-cyan-500/40'"
                      class="px-2 py-0.5 rounded-lg text-[9px] font-bold uppercase border whitespace-nowrap"
                    >
                      {{ src.tier === 'OfficialAgency' ? '🏛️ Official' : '📰 Accredited' }}
                    </span>
                  </div>
                }
              </div>
            }
          </aside>
        </div>
      }

      <!-- Quick Action Feedback Toast -->
      @if (actionToast(); as toast) {
        <div class="fixed bottom-20 left-1/2 -translate-x-1/2 z-50 px-4 py-2 rounded-2xl bg-slate-900/95 border border-cyan-500/50 text-cyan-300 text-xs font-semibold shadow-2xl backdrop-blur-md">
          {{ toast }}
        </div>
      }

      <!-- Saved Watchlist ("My Places") Slide-Over Drawer -->
      @if (isPlacesDrawerOpen()) {
        <div
          class="fixed inset-0 z-50 bg-slate-950/60 backdrop-blur-xs flex justify-end"
          (click)="isPlacesDrawerOpen.set(false)"
        >
          <aside
            class="w-full max-w-sm h-full bg-slate-900 border-l border-slate-800 shadow-2xl flex flex-col"
            (click)="$event.stopPropagation()"
          >
            <div class="p-4 border-b border-slate-800 flex items-center justify-between">
              <div>
                <h2 class="text-sm font-extrabold text-white">📌 My Watchlist Places</h2>
                <p class="text-[11px] text-slate-400">Get targeted alerts when hazards hit your saved PH areas</p>
              </div>
              <button
                type="button"
                (click)="isPlacesDrawerOpen.set(false)"
                class="w-8 h-8 rounded-lg bg-slate-800 hover:bg-slate-700 text-slate-300 text-sm"
              >
                ✕
              </button>
            </div>

            <!-- Save Current Map Center Form -->
            <div class="p-4 border-b border-slate-800 space-y-2.5 bg-slate-950/50">
              <div class="text-xs font-bold text-slate-200">Save Current Map Center</div>
              <input
                type="text"
                [value]="newPlaceLabel()"
                (input)="newPlaceLabel.set($any($event.target).value)"
                placeholder="Label (e.g., Home - Marikina, Office - BGC)"
                class="w-full px-3 py-2 rounded-xl bg-slate-900 border border-slate-700 text-xs text-white placeholder-slate-500"
              />
              <div class="flex items-center gap-2">
                <select
                  [value]="newPlaceRadius()"
                  (change)="newPlaceRadius.set(+$any($event.target).value)"
                  class="px-2.5 py-2 rounded-xl bg-slate-900 border border-slate-700 text-xs text-slate-200"
                >
                  <option [value]="2000">2 km radius</option>
                  <option [value]="3000">3 km radius</option>
                  <option [value]="5000">5 km radius</option>
                  <option [value]="10000">10 km radius</option>
                </select>
                <button
                  type="button"
                  (click)="saveCurrentMapCenter()"
                  class="flex-1 py-2 rounded-xl bg-amber-500 hover:bg-amber-400 text-slate-950 font-bold text-xs transition"
                >
                  + Pin This Area
                </button>
              </div>
              <button
                type="button"
                (click)="findNearestSafeShelter()"
                class="w-full py-2 rounded-xl bg-emerald-600/90 hover:bg-emerald-500 text-white font-bold text-xs transition"
              >
                🏥 Find Nearest Hazard-Free Evacuation Shelter
              </button>
            </div>

            <!-- Saved Places List -->
            <div class="flex-1 overflow-y-auto p-4 space-y-2.5">
              @if (watchlistService.places().length === 0) {
                <div class="text-center py-8 text-xs text-slate-400 space-y-1">
                  <div class="text-2xl">📍</div>
                  <p>No saved places yet.</p>
                  <p class="text-[11px] text-slate-500">Pan the map to your home, work, or family's city and click "Pin This Area".</p>
                </div>
              } @else {
                @for (place of watchlistService.places(); track place.id) {
                  <div class="p-3 rounded-xl bg-slate-800/80 border border-slate-700/80 flex items-center justify-between gap-2">
                    <button
                      type="button"
                      (click)="flyToWatchedPlace(place)"
                      class="text-left flex-1 min-w-0"
                    >
                      <div class="font-bold text-xs text-white truncate">{{ place.label }}</div>
                      <div class="text-[11px] text-slate-400">
                        {{ place.radiusMeters / 1000 }} km radius ·
                        <span class="text-cyan-300 font-semibold">
                          {{ watchlistService.countActiveIncidentsNear(place, activeReports()) }} nearby
                        </span>
                      </div>
                    </button>
                    <button
                      type="button"
                      (click)="watchlistService.removePlace(place.id)"
                      title="Remove watched place"
                      class="px-2 py-1 rounded-lg bg-slate-900 hover:bg-rose-900/70 text-slate-400 hover:text-rose-200 text-xs"
                    >
                      🗑️
                    </button>
                  </div>
                }
              }
            </div>
          </aside>
        </div>
      }

      <!-- Offline Go-Bag & Disaster Readiness Checklist Modal -->
      @if (isGoBagOpen()) {
        <div
          class="fixed inset-0 z-50 bg-slate-950/70 backdrop-blur-xs flex items-center justify-center p-4"
          (click)="isGoBagOpen.set(false)"
        >
          <div
            class="w-full max-w-md rounded-2xl bg-slate-900 border border-slate-700 shadow-2xl overflow-hidden flex flex-col max-h-[85vh]"
            (click)="$event.stopPropagation()"
          >
            <div class="p-4 border-b border-slate-800 flex items-center justify-between">
              <div>
                <h2 class="text-sm font-extrabold text-white">🎒 {{ i18n.t('checklistTitle') }}</h2>
                <p class="text-[11px] text-slate-400">{{ i18n.t('checklistSubtitle') }}</p>
              </div>
              <button
                type="button"
                (click)="isGoBagOpen.set(false)"
                class="w-8 h-8 rounded-lg bg-slate-800 hover:bg-slate-700 text-slate-300 text-sm"
              >
                ✕
              </button>
            </div>
            <div class="p-4 overflow-y-auto space-y-2">
              @for (item of goBagItems(); track item.id) {
                <label class="flex items-start gap-2.5 p-2.5 rounded-xl bg-slate-950/80 border border-slate-800 cursor-pointer hover:border-emerald-500/40">
                  <input
                    type="checkbox"
                    [checked]="item.checked"
                    (change)="toggleGoBagItem(item.id)"
                    class="mt-0.5 accent-emerald-500 w-4 h-4"
                  />
                  <div class="text-xs">
                    <div class="font-semibold" [class.line-through]="item.checked" [class.text-slate-500]="item.checked" [class.text-slate-100]="!item.checked">
                      {{ i18n.lang() === 'fil' ? item.fil : item.en }}
                    </div>
                    <div class="text-[10px] text-slate-500">{{ item.category }}</div>
                  </div>
                </label>
              }
            </div>
          </div>
        </div>
      }

      <!-- Mobile-First Tools & Map Layers Slide-Over Menu -->
      @if (isToolsMenuOpen()) {
        <div
          class="fixed inset-0 z-50 bg-slate-950/60 backdrop-blur-xs flex justify-end"
          (click)="isToolsMenuOpen.set(false)"
        >
          <aside
            class="w-full max-w-xs h-full bg-slate-900 border-l border-slate-800 shadow-2xl flex flex-col overflow-y-auto"
            (click)="$event.stopPropagation()"
          >
            <div class="p-4 border-b border-slate-800 flex items-center justify-between">
              <div>
                <h2 class="text-sm font-extrabold text-white">☰ Map Layers &amp; Tools</h2>
                <p class="text-[11px] text-slate-400">One-tap emergency &amp; navigation tools</p>
              </div>
              <button
                type="button"
                (click)="isToolsMenuOpen.set(false)"
                class="w-8 h-8 rounded-lg bg-slate-800 hover:bg-slate-700 text-slate-300 text-sm"
              >
                ✕
              </button>
            </div>

            <div class="p-4 space-y-5 text-xs">
              <!-- Map Layers -->
              <div class="space-y-2">
                <div class="text-[10px] font-bold uppercase tracking-wider text-slate-400">Map Overlays</div>
                <div class="grid grid-cols-2 gap-2">
                  <button
                    type="button"
                    (click)="toggleRainRadar()"
                    [class]="radarEnabled() ? 'bg-sky-600/30 border-sky-400 text-sky-200' : 'bg-slate-800 border-slate-700 text-slate-200'"
                    class="p-2.5 rounded-xl border font-semibold text-left"
                  >
                    🌧️ {{ radarEnabled() ? 'Radar On' : 'Rain Radar' }}
                  </button>
                  <button
                    type="button"
                    (click)="toggleSheltersLayer()"
                    [class]="sheltersEnabled() ? 'bg-emerald-600/30 border-emerald-400 text-emerald-200' : 'bg-slate-800 border-slate-700 text-slate-200'"
                    class="p-2.5 rounded-xl border font-semibold text-left"
                  >
                    🏥 {{ sheltersEnabled() ? 'Shelters On' : 'Shelters' }}
                  </button>
                  <button
                    type="button"
                    (click)="toggleQuakesLayer()"
                    [class]="quakesEnabled() ? 'bg-purple-600/30 border-purple-400 text-purple-200' : 'bg-slate-800 border-slate-700 text-slate-200'"
                    class="p-2.5 rounded-xl border font-semibold text-left"
                  >
                    🌋 {{ quakesEnabled() ? 'Quakes On' : 'Live Quakes' }}
                  </button>
                  <button
                    type="button"
                    (click)="cycleMapStyle()"
                    class="p-2.5 rounded-xl border bg-slate-800 border-slate-700 text-slate-200 font-semibold text-left"
                  >
                    🗺️ {{ mapStyle() }}
                  </button>
                  <button
                    type="button"
                    (click)="toggleDensityLayer()"
                    [class]="densityEnabled() ? 'bg-orange-600/30 border-orange-400 text-orange-200' : 'bg-slate-800 border-slate-700 text-slate-200'"
                    class="p-2.5 rounded-xl border font-semibold text-left"
                  >
                    🔥 {{ densityEnabled() ? 'Density On' : 'Density Halo' }}
                  </button>
                  <button
                    type="button"
                    (click)="isToolsMenuOpen.set(false); openWeatherModal()"
                    class="p-2.5 rounded-xl border bg-slate-800 border-slate-700 text-sky-200 font-semibold text-left"
                  >
                    ⛅ PH Weather
                  </button>
                </div>

                <!-- Time-Window Recency Filter -->
                <div class="pt-1">
                  <div class="text-[10px] font-bold uppercase tracking-wider text-slate-400 mb-1.5">Time Window Filter</div>
                  <div class="grid grid-cols-4 gap-1.5">
                    @for (win of timeWindows; track win.label) {
                      <button
                        type="button"
                        (click)="setTimeWindow(win.hours)"
                        [class]="timeWindowHours() === win.hours ? 'bg-cyan-600 text-white border-cyan-400' : 'bg-slate-800 text-slate-300 border-slate-700'"
                        class="py-1.5 rounded-lg border text-[11px] font-bold"
                      >
                        {{ win.label }}
                      </button>
                    }
                  </div>
                </div>
              </div>

              <!-- Emergency & Personal Tools -->
              <div class="space-y-1.5">
                <div class="text-[10px] font-bold uppercase tracking-wider text-slate-400">Safety &amp; Personal</div>
                <button
                  type="button"
                  (click)="isToolsMenuOpen.set(false); openSosModal()"
                  class="w-full px-3 py-2.5 rounded-xl bg-emerald-500/15 hover:bg-emerald-500/25 border border-emerald-500/35 text-emerald-200 font-bold text-left"
                >
                  🆘 Family Safety Check-In / SOS
                </button>
                <button
                  type="button"
                  (click)="isToolsMenuOpen.set(false); isPlacesDrawerOpen.set(true)"
                  class="w-full px-3 py-2.5 rounded-xl bg-slate-800 hover:bg-slate-700 border border-slate-700 text-amber-200 font-semibold text-left flex justify-between"
                >
                  <span>📌 My Watchlist Places</span>
                  <span class="text-slate-400">{{ watchlistService.places().length }}</span>
                </button>
                <button
                  type="button"
                  (click)="isToolsMenuOpen.set(false); isGoBagOpen.set(true)"
                  class="w-full px-3 py-2.5 rounded-xl bg-slate-800 hover:bg-slate-700 border border-slate-700 text-slate-200 font-semibold text-left"
                >
                  🎒 Offline Go-Bag Checklist
                </button>
                <button
                  type="button"
                  (click)="i18n.toggle()"
                  class="w-full px-3 py-2.5 rounded-xl bg-slate-800 hover:bg-slate-700 border border-slate-700 text-slate-200 font-semibold text-left flex justify-between"
                >
                  <span>🌐 Language / Wika</span>
                  <span class="font-bold text-cyan-300">{{ i18n.lang() === 'en' ? 'English' : 'Filipino' }}</span>
                </button>
              </div>

              <!-- Platform Pages -->
              <div class="space-y-1.5">
                <div class="text-[10px] font-bold uppercase tracking-wider text-slate-400">Explore Platform</div>
                <a
                  routerLink="/help-board"
                  (click)="isToolsMenuOpen.set(false)"
                  class="block w-full px-3 py-2.5 rounded-xl bg-rose-500/15 hover:bg-rose-500/25 border border-rose-500/35 text-rose-200 font-bold"
                >
                  🤝 Community Relief &amp; Rescue Board
                </a>
                <a
                  routerLink="/route-check"
                  (click)="isToolsMenuOpen.set(false)"
                  class="block w-full px-3 py-2.5 rounded-xl bg-slate-800 hover:bg-slate-700 border border-slate-700 text-emerald-300 font-semibold"
                >
                  🛣️ Commuter Safe Route Checker
                </a>
                <a
                  routerLink="/audit"
                  (click)="isToolsMenuOpen.set(false)"
                  class="block w-full px-3 py-2.5 rounded-xl bg-slate-800 hover:bg-slate-700 border border-slate-700 text-cyan-300 font-semibold"
                >
                  🏠 Multi-Hazard Property Auditor
                </a>
                <a
                  routerLink="/analytics"
                  (click)="isToolsMenuOpen.set(false)"
                  class="block w-full px-3 py-2.5 rounded-xl bg-slate-800 hover:bg-slate-700 border border-slate-700 text-indigo-300 font-semibold"
                >
                  📊 Incident Analytics &amp; Open Data
                </a>
                <button
                  type="button"
                  (click)="triggerNewsIngest(); isToolsMenuOpen.set(false)"
                  [disabled]="isIngestingNews()"
                  class="w-full px-3 py-2.5 rounded-xl bg-slate-800 hover:bg-slate-700 border border-slate-700 text-slate-200 font-semibold text-left disabled:opacity-50"
                >
                  📡 {{ isIngestingNews() ? 'Syncing Feeds...' : 'Sync Accredited PH News Feeds' }}
                </button>
                <a
                  routerLink="/admin"
                  (click)="isToolsMenuOpen.set(false)"
                  class="block w-full px-3 py-2.5 rounded-xl bg-slate-950 hover:bg-slate-800 border border-slate-800 text-slate-400 font-semibold"
                >
                  ⚙️ Admin &amp; Operations Console
                </a>
              </div>
            </div>
          </aside>
        </div>
      }

      <!-- Family Safety Check-In & 1-Tap SOS Location Card Modal -->
      @if (isSosModalOpen()) {
        <div
          class="fixed inset-0 z-50 bg-slate-950/75 backdrop-blur-xs flex items-center justify-center p-4"
          (click)="isSosModalOpen.set(false)"
        >
          <div
            class="w-full max-w-md rounded-2xl bg-slate-900 border border-slate-700 shadow-2xl overflow-hidden"
            (click)="$event.stopPropagation()"
          >
            <div class="p-4 border-b border-slate-800 flex items-center justify-between">
              <div>
                <h2 class="text-sm font-extrabold text-white">🆘 Family Safety Check-In &amp; SOS</h2>
                <p class="text-[11px] text-slate-400">Share your GPS pin, status &amp; nearest safe shelter via Messenger/Viber/SMS</p>
              </div>
              <button
                type="button"
                (click)="isSosModalOpen.set(false)"
                class="w-8 h-8 rounded-lg bg-slate-800 hover:bg-slate-700 text-slate-300 text-sm"
              >
                ✕
              </button>
            </div>

            <div class="p-4 space-y-3 text-xs">
              <!-- Status Toggle -->
              <div class="grid grid-cols-2 gap-2">
                <button
                  type="button"
                  (click)="sosStatus.set('safe')"
                  [class]="sosStatus() === 'safe' ? 'bg-emerald-600 text-white border-emerald-400' : 'bg-slate-800 text-slate-300 border-slate-700'"
                  class="py-2.5 rounded-xl border font-bold"
                >
                  ✅ I'm Safe
                </button>
                <button
                  type="button"
                  (click)="sosStatus.set('help')"
                  [class]="sosStatus() === 'help' ? 'bg-rose-600 text-white border-rose-400' : 'bg-slate-800 text-slate-300 border-slate-700'"
                  class="py-2.5 rounded-xl border font-bold"
                >
                  🆘 Need Help
                </button>
              </div>

              <input
                type="text"
                [value]="sosName()"
                (input)="sosName.set($any($event.target).value)"
                placeholder="Your name (optional, e.g. Juan)"
                class="w-full px-3 py-2 rounded-xl bg-slate-950 border border-slate-700 text-white placeholder-slate-500"
              />

              <input
                type="text"
                [value]="sosNote()"
                (input)="sosNote.set($any($event.target).value)"
                placeholder="Short note (e.g. Safe on 2nd floor, phone battery 35%)"
                class="w-full px-3 py-2 rounded-xl bg-slate-950 border border-slate-700 text-white placeholder-slate-500"
              />

              <!-- Preview -->
              <div class="p-3 rounded-xl bg-slate-950 border border-slate-800 text-[11px] text-slate-300 whitespace-pre-line font-mono max-h-40 overflow-y-auto">
                {{ buildSosMessage() }}
              </div>

              <div class="grid grid-cols-2 gap-2 pt-1">
                <button
                  type="button"
                  (click)="shareSosStatus()"
                  class="py-2.5 rounded-xl bg-cyan-600 hover:bg-cyan-500 text-white font-bold"
                >
                  📤 1-Tap Share
                </button>
                <button
                  type="button"
                  (click)="copySosStatus()"
                  class="py-2.5 rounded-xl bg-slate-800 hover:bg-slate-700 text-slate-100 font-bold border border-slate-700"
                >
                  📋 Copy Message
                </button>
              </div>
            </div>
          </div>
        </div>
      }

      <!-- Live PH Weather & Rainfall Telemetry Modal -->
      @if (isWeatherOpen()) {
        <div
          class="fixed inset-0 z-50 bg-slate-950/75 backdrop-blur-xs flex items-center justify-center p-4"
          (click)="isWeatherOpen.set(false)"
        >
          <div
            class="w-full max-w-lg rounded-2xl bg-slate-900 border border-slate-700 shadow-2xl overflow-hidden"
            (click)="$event.stopPropagation()"
          >
            <div class="p-4 border-b border-slate-800 flex items-center justify-between">
              <div>
                <h2 class="text-sm font-extrabold text-white">⛅ Live PH Regional Weather &amp; Rainfall Telemetry</h2>
                <p class="text-[11px] text-slate-400">Real-time precipitation, wind &amp; PAGASA-style rainfall alerts across 6 hubs</p>
              </div>
              <button
                type="button"
                (click)="isWeatherOpen.set(false)"
                class="w-8 h-8 rounded-lg bg-slate-800 hover:bg-slate-700 text-slate-300 text-sm"
              >
                ✕
              </button>
            </div>
            <div class="p-4 grid grid-cols-1 sm:grid-cols-2 gap-2.5 max-h-[75vh] overflow-y-auto text-xs">
              @if (phWeather().length === 0) {
                <div class="col-span-full text-center py-6 text-slate-400">Loading live Philippine weather telemetry...</div>
              } @else {
                @for (w of phWeather(); track w.city) {
                  <div class="p-3 rounded-xl bg-slate-950 border border-slate-800 space-y-1">
                    <div class="flex items-center justify-between">
                      <span class="font-bold text-white">{{ w.city }}</span>
                      <span class="text-[10px] px-2 py-0.5 rounded-full bg-slate-800 text-cyan-300 font-bold">{{ w.region }}</span>
                    </div>
                    <div class="text-slate-300">
                      🌡️ {{ w.temperatureC }}°C · 🌧️ {{ w.precipitationMm }} mm/h · 💨 {{ w.windKmh }} km/h
                    </div>
                    <div
                      class="text-[11px] font-bold"
                      [class.text-rose-400]="w.rainfallAlert === 'Red Warning'"
                      [class.text-orange-400]="w.rainfallAlert === 'Orange Warning'"
                      [class.text-amber-300]="w.rainfallAlert === 'Yellow Warning'"
                      [class.text-sky-300]="w.rainfallAlert === 'Light Rain'"
                      [class.text-emerald-400]="w.rainfallAlert === 'Clear'"
                    >
                      {{ w.rainfallAlert }}
                    </div>
                  </div>
                }
              }
            </div>
          </div>
        </div>
      }

      <!-- Report Incident Modal -->
      @if (isReportModalOpen()) {
        <app-report-incident
          [currentLat]="geoService.currentCoords().lat"
          [currentLng]="geoService.currentCoords().lng"
          (close)="isReportModalOpen.set(false)"
          (reportCreated)="onNewReportCreated($event)"
        />
      }
    </div>
  `
})
export class LiveMapComponent implements OnInit {
  private readonly mapContainer = viewChild.required<ElementRef<HTMLDivElement>>('mapContainer');
  private readonly apiService = inject(FloodApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly destroyRef = inject(DestroyRef);
  public readonly signalrService = inject(SignalRService);
  public readonly geoService = inject(GeolocationService);
  public readonly watchlistService = inject(WatchlistService);
  public readonly i18n = inject(I18nService);

  private map: L.Map | null = null;
  private baseTileLayer: L.TileLayer | null = null;
  private radarTileLayer: L.TileLayer | null = null;
  private sheltersLayer: L.LayerGroup | null = null;
  private quakesLayer: L.LayerGroup | null = null;
  private densityLayer: L.LayerGroup | null = null;
  private markersLayer: MarkerClusterGroup | null = null;

  public readonly selectedVehicle = signal<VehicleType>('All');
  public readonly selectedHazard = signal<HazardType | 'All'>('All');
  public readonly trendingOnly = signal<boolean>(false);
  public readonly isReportModalOpen = signal<boolean>(false);
  public readonly isHotlinesOpen = signal<boolean>(false);
  public readonly isFeedDrawerOpen = signal<boolean>(false);
  public readonly isPlacesDrawerOpen = signal<boolean>(false);
  public readonly isGoBagOpen = signal<boolean>(false);
  public readonly isToolsMenuOpen = signal<boolean>(false);
  public readonly isSosModalOpen = signal<boolean>(false);
  public readonly isWeatherOpen = signal<boolean>(false);
  public readonly isEmbedMode = signal<boolean>(false);
  public readonly newPlaceLabel = signal<string>('');
  public readonly newPlaceRadius = signal<number>(3000);
  public readonly radarEnabled = signal<boolean>(false);
  public readonly sheltersEnabled = signal<boolean>(false);
  public readonly quakesEnabled = signal<boolean>(false);
  public readonly densityEnabled = signal<boolean>(false);
  public readonly timeWindowHours = signal<number | null>(null);
  public readonly phWeather = signal<RegionalWeather[]>([]);
  public readonly timeWindows: { label: string; hours: number | null }[] = [
    { label: 'All', hours: null },
    { label: '1h', hours: 1 },
    { label: '6h', hours: 6 },
    { label: '24h', hours: 24 }
  ];
  public readonly sosStatus = signal<'safe' | 'help'>('safe');
  public readonly sosName = signal<string>('');
  public readonly sosNote = signal<string>('');
  public readonly sosNearestShelter = signal<EvacuationCenter | null>(null);
  public readonly mapStyle = signal<'Street' | 'Dark' | 'Terrain'>('Street');
  public readonly isOffline = signal<boolean>(typeof navigator !== 'undefined' ? !navigator.onLine : false);
  public readonly incidentSummary = signal<IncidentSummary | null>(null);
  public readonly feedTab = signal<'alerts' | 'sources'>('alerts');
  public readonly feedSourceFilter = signal<SourceTier | 'All'>('All');

  public readonly goBagItems = signal<{ id: string; category: string; en: string; fil: string; checked: boolean }[]>(
    this.loadGoBagChecklist()
  );
  public readonly officialFeed = signal<FloodReport[]>([]);
  public readonly trustedSources = signal<TrustedSource[]>([]);
  public readonly notificationsEnabled = signal<boolean>(false);
  public readonly actionToast = signal<string | null>(null);
  public readonly showMobileLegend = signal<boolean>(false);
  public readonly showTrendingPanel = signal<boolean>(true);
  public readonly isIngestingNews = signal<boolean>(false);
  public readonly activeReports = signal<FloodReport[]>([]);
  public readonly trendingHotspots = signal<FloodReport[]>([]);
  public readonly recentBroadcast = signal<FloodReport | null>(null);
  public readonly searchQuery = signal<string>('');
  public readonly searchResults = signal<LocationSearchResult[]>([]);
  public readonly isSearchingLocation = signal<boolean>(false);
  private searchTimer: ReturnType<typeof setTimeout> | null = null;

  public readonly hazardFilterChips: { value: HazardType | 'All'; label: string; emoji: string }[] = [
    { value: 'All', label: 'All', emoji: '🧭' },
    { value: 'Flood', label: 'Flood', emoji: '🌊' },
    { value: 'Fire', label: 'Fire', emoji: '🔥' },
    { value: 'Landslide', label: 'Landslide', emoji: '⛰️' },
    { value: 'Earthquake', label: 'Quake', emoji: '🌋' },
    { value: 'Roadblock', label: 'Roadblock', emoji: '🚧' }
  ];

  public readonly emergencyHotlines = [
    { emoji: '🆘', name: 'National Emergency Hotline', scope: 'Police, Fire, Medical (Nationwide 24/7)', display: '911', tel: '911' },
    { emoji: '🔥', name: 'Bureau of Fire Protection (BFP)', scope: 'Fire Response & Rescue Dispatch', display: '(02) 8426-0219', tel: '+63284260219' },
    { emoji: '🌀', name: 'NDRRMC Operations Center', scope: 'National Disaster Risk Reduction', display: '(02) 8911-5061', tel: '+63289115061' },
    { emoji: '🚦', name: 'MMDA Metrobase', scope: 'Metro Manila Flood & Traffic Rescue', display: '136', tel: '136' },
    { emoji: '🏥', name: 'Philippine Red Cross', scope: 'Ambulance, Blood & Disaster Relief', display: '143', tel: '143' },
    { emoji: '🌋', name: 'DOST-PHIVOLCS', scope: 'Earthquake & Volcano Monitoring', display: '(02) 8426-1468', tel: '+63284261468' }
  ];

  ngOnInit(): void {
    // Support ?embed=1 clean iframe mode for LGU & news sites
    const embedParam = this.route.snapshot.queryParamMap.get('embed');
    if (embedParam === '1' || embedParam === 'true') {
      this.isEmbedMode.set(true);
    }

    // Track browser online/offline state for PWA offline indicator
    if (typeof window !== 'undefined') {
      const onOnline = () => this.isOffline.set(false);
      const onOffline = () => this.isOffline.set(true);
      window.addEventListener('online', onOnline);
      window.addEventListener('offline', onOffline);
      this.destroyRef.onDestroy(() => {
        window.removeEventListener('online', onOnline);
        window.removeEventListener('offline', onOffline);
      });
    }

    // Restore saved browser notification preference if permission is still granted
    if (typeof window !== 'undefined' && 'Notification' in window) {
      const saved = localStorage.getItem('bahaguard_alerts_enabled') === 'true';
      if (saved && Notification.permission === 'granted') {
        this.notificationsEnabled.set(true);
      }
    }

    // Listen for live SignalR flood pushes
    this.signalrService.newReport$
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((report) => {
        this.handleLiveReportPushed(report);
        this.loadIncidentSummary();

        const matchedPlaces = this.watchlistService.findMatchingPlaces(report.latitude, report.longitude);
        if (matchedPlaces.length > 0) {
          this.sendBrowserNotification(report, `Watchlist Alert near ${matchedPlaces[0].label}`);
        } else if (report.sourceTier === 'OfficialAgency') {
          this.sendBrowserNotification(report, 'Official Agency Alert');
        }
      });

    // Listen for real-time Trending Hotspot promotions
    this.signalrService.trendingAlert$
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((report) => {
        this.upsertTrendingHotspot(report);
        this.sendBrowserNotification(report, 'Trending Hotspot Alert');
      });

    // Listen for real-time Dismissed / Resolved / Receding status updates
    this.signalrService.reportStatusUpdate$
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(({ reportId, status }) => {
        if (status === 'Dismissed' || status === 'Resolved') {
          this.activeReports.update((list) => list.filter((r) => r.id !== reportId));
          this.trendingHotspots.update((list) => list.filter((r) => r.id !== reportId));
          this.renderMarkers();
          this.loadIncidentSummary();
        } else {
          this.activeReports.update((list) =>
            list.map((r) => (r.id === reportId ? { ...r, status, isTrending: status === 'Active' ? r.isTrending : false } : r))
          );
          if (status !== 'Active') {
            this.trendingHotspots.update((list) => list.filter((r) => r.id !== reportId));
          }
          this.renderMarkers();
        }
      });
  }

  ngAfterViewInit(): void {
    this.initMap();
    this.loadNearbyReports();
    this.loadTrendingHotspots();
    this.loadIncidentSummary();
    this.loadOfficialAdvisories();

    // Support shareable deep-links (?incident=<id>)
    const incidentId = this.route.snapshot.queryParamMap.get('incident');
    if (incidentId) {
      this.apiService
        .getReportById(incidentId)
        .pipe(takeUntilDestroyed(this.destroyRef))
        .subscribe({
          next: (report) => this.focusOnTrendingHotspot(report),
          error: () => { /* ignore invalid deep-link IDs */ }
        });
    }
  }

  public readonly officialAdvisories = signal<OfficialAdvisory[]>([]);
  public readonly advisoryIndex = signal<number>(0);
  public readonly advisoryDismissed = signal<boolean>(false);

  public currentAdvisory(): OfficialAdvisory | null {
    const list = this.officialAdvisories();
    if (list.length === 0) return null;
    return list[this.advisoryIndex() % list.length];
  }

  public nextAdvisory(): void {
    const len = this.officialAdvisories().length;
    if (len > 1) {
      this.advisoryIndex.update((i) => (i + 1) % len);
    }
  }

  public openAdvisory(adv: OfficialAdvisory): void {
    if (adv.latitude && adv.longitude && this.map) {
      this.map.flyTo([adv.latitude, adv.longitude], 15, { duration: 1.0 });
      this.showToast(`🏛️ ${adv.agency}: ${adv.title}`);
      return;
    }
    if (adv.sourceUrl && typeof window !== 'undefined') {
      window.open(adv.sourceUrl, '_blank', 'noopener,noreferrer');
    }
  }

  private loadOfficialAdvisories(): void {
    this.apiService
      .getOfficialAdvisories(8)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (items) => this.officialAdvisories.set(items),
        error: () => { /* ignore non-critical advisory fetch error */ }
      });
  }

  @HostListener('document:keydown.escape')
  public closeAllModalsOnEscape(): void {
    this.isToolsMenuOpen.set(false);
    this.isSosModalOpen.set(false);
    this.isWeatherOpen.set(false);
    this.isGoBagOpen.set(false);
    this.isPlacesDrawerOpen.set(false);
    this.isFeedDrawerOpen.set(false);
    this.isHotlinesOpen.set(false);
    this.isReportModalOpen.set(false);
  }

  private moveendTimer: ReturnType<typeof setTimeout> | null = null;

  private initMap(): void {
    const coords = this.geoService.currentCoords();

    this.map = L.map(this.mapContainer().nativeElement, {
      center: [coords.lat, coords.lng],
      zoom: 14,
      zoomControl: false
    });

    // Add Zoom Control at bottom left so it doesn't overlap bottom right FABs
    L.control.zoom({ position: 'bottomleft' }).addTo(this.map);

    this.applyBaseTileLayer('Street');

    this.markersLayer = new MarkerClusterGroup({
      maxClusterRadius: 45,
      spiderfyOnMaxZoom: true,
      showCoverageOnHover: false,
      zoomToBoundsOnClick: true
    });
    this.map.addLayer(this.markersLayer as unknown as L.Layer);

    // Commuter current GPS blue marker
    this.addCommuterGpsMarker(coords.lat, coords.lng);

    // Dynamically load incidents whenever the user pans or zooms to a new PH area
    this.map.on('moveend', () => {
      if (this.moveendTimer) {
        clearTimeout(this.moveendTimer);
      }
      this.moveendTimer = setTimeout(() => {
        if (!this.map) return;
        const center = this.map.getCenter();
        const bounds = this.map.getBounds();
        const halfDiagonal = bounds.getNorthEast().distanceTo(bounds.getSouthWest()) / 2;
        const dynamicRadius = Math.round(Math.min(50000, Math.max(2500, halfDiagonal)));
        this.loadNearbyReports(center.lat, center.lng, dynamicRadius);
      }, 450);
    });

    // Prevent Leaflet & timer leaks when navigating away from the map
    this.destroyRef.onDestroy(() => {
      if (this.moveendTimer) clearTimeout(this.moveendTimer);
      if (this.searchTimer) clearTimeout(this.searchTimer);
      if (this.map) {
        this.map.remove();
        this.map = null;
      }
    });
  }

  private applyBaseTileLayer(style: 'Street' | 'Dark' | 'Terrain'): void {
    if (!this.map) return;
    if (this.baseTileLayer) {
      this.map.removeLayer(this.baseTileLayer);
    }

    const config =
      style === 'Dark'
        ? {
            url: 'https://{s}.basemaps.cartocdn.com/dark_all/{z}/{x}/{y}{r}.png',
            attribution: '© OpenStreetMap contributors © CARTO'
          }
        : style === 'Terrain'
          ? {
              url: 'https://{s}.tile.opentopomap.org/{z}/{x}/{y}.png',
              attribution: '© OpenStreetMap contributors, SRTM | OpenTopoMap'
            }
          : {
              url: 'https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png',
              attribution: '© <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a> contributors • BahaGuard AI'
            };

    this.baseTileLayer = L.tileLayer(config.url, {
      maxZoom: style === 'Terrain' ? 17 : 19,
      attribution: config.attribution
    }).addTo(this.map);
    this.baseTileLayer.bringToBack();
  }

  public cycleMapStyle(): void {
    const order: ('Street' | 'Dark' | 'Terrain')[] = ['Street', 'Dark', 'Terrain'];
    const next = order[(order.indexOf(this.mapStyle()) + 1) % order.length];
    this.mapStyle.set(next);
    this.applyBaseTileLayer(next);
    this.showToast(`🗺️ Map style: ${next}`);
  }

  public toggleRainRadar(): void {
    if (!this.map) return;

    if (this.radarEnabled()) {
      if (this.radarTileLayer) {
        this.map.removeLayer(this.radarTileLayer);
        this.radarTileLayer = null;
      }
      this.radarEnabled.set(false);
      this.showToast('🌧️ Precipitation radar hidden');
      return;
    }

    fetch('https://api.rainviewer.com/public/weather-maps.json')
      .then((res) => res.json())
      .then((data) => {
        const frames = data?.radar?.past;
        const latest = Array.isArray(frames) && frames.length > 0 ? frames[frames.length - 1] : null;
        const host = data?.host || 'https://tilecache.rainviewer.com';
        if (!latest?.path || !this.map) {
          this.showToast('🌧️ Rain radar currently unavailable');
          return;
        }
        this.radarTileLayer = L.tileLayer(`${host}${latest.path}/256/{z}/{x}/{y}/2/1_1.png`, {
          opacity: 0.55,
          zIndex: 400,
          attribution: 'Radar © RainViewer'
        }).addTo(this.map);
        this.radarEnabled.set(true);
        this.showToast('🌧️ Live RainViewer radar enabled');
      })
      .catch(() => {
        this.showToast('🌧️ Could not load RainViewer radar (check connection)');
      });
  }

  public loadIncidentSummary(): void {
    this.apiService
      .getIncidentSummary()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (summary) => this.incidentSummary.set(summary),
        error: () => { /* ignore non-critical summary fetch errors */ }
      });
  }

  public saveCurrentMapCenter(): void {
    const center = this.map ? this.map.getCenter() : this.geoService.currentCoords();
    const label = this.newPlaceLabel().trim() || `Watched Area (${center.lat.toFixed(2)}, ${center.lng.toFixed(2)})`;
    this.watchlistService.addPlace({
      label,
      city: 'Philippines',
      latitude: center.lat,
      longitude: center.lng,
      radiusMeters: this.newPlaceRadius()
    });
    this.newPlaceLabel.set('');
    this.showToast(`📌 Saved "${label}" to My Places`);
  }

  public flyToWatchedPlace(place: WatchedPlace): void {
    this.isPlacesDrawerOpen.set(false);
    this.geoService.selectPreset({
      name: place.label,
      lat: place.latitude,
      lng: place.longitude,
      district: place.city
    });
    if (this.map) {
      this.map.flyTo([place.latitude, place.longitude], 14, { duration: 1.0 });
    }
    this.loadNearbyReports();
  }

  public toggleSheltersLayer(): void {
    if (!this.map) return;

    if (this.sheltersEnabled()) {
      if (this.sheltersLayer) {
        this.map.removeLayer(this.sheltersLayer);
        this.sheltersLayer = null;
      }
      this.sheltersEnabled.set(false);
      this.showToast('🏥 Evacuation shelters hidden');
      return;
    }

    const center = this.map.getCenter();
    this.apiService
      .getNearbyEvacuationCenters(center.lat, center.lng, 50000, false)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (centers) => {
          this.renderShelterMarkers(centers);
          this.sheltersEnabled.set(true);
          this.showToast(`🏥 Showing ${centers.length} evacuation shelter(s)`);
        },
        error: () => this.showToast('🏥 Could not load evacuation shelters')
      });
  }

  public findNearestSafeShelter(): void {
    const coords = this.geoService.currentCoords();
    this.isPlacesDrawerOpen.set(false);
    this.apiService
      .getNearestSafeEvacuationCenter(coords.lat, coords.lng)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (shelter) => {
          this.renderShelterMarkers([shelter]);
          this.sheltersEnabled.set(true);
          if (this.map) {
            this.map.flyTo([shelter.latitude, shelter.longitude], 15, { duration: 1.1 });
          }
          const km = (shelter.distanceMeters / 1000).toFixed(1);
          this.showToast(`🏥 Nearest safe shelter: ${shelter.name} (${km} km)`);
        },
        error: () => this.showToast('🏥 Could not locate nearest safe shelter')
      });
  }

  private renderShelterMarkers(centers: EvacuationCenter[]): void {
    if (!this.map) return;
    if (this.sheltersLayer) {
      this.map.removeLayer(this.sheltersLayer);
    }

    const group = L.layerGroup();
    for (const c of centers) {
      const icon = L.divIcon({
        html: `<div class="w-8 h-8 rounded-xl ${c.isHazardFree ? 'bg-emerald-600 border-emerald-200' : 'bg-amber-600 border-amber-200'} border-2 shadow-lg flex items-center justify-center text-sm">🏥</div>`,
        className: 'shelter-pin',
        iconSize: [32, 32],
        iconAnchor: [16, 16]
      });

      const statusBadge = c.isHazardFree
        ? '<span style="color:#34d399;font-weight:700;">✅ Hazard-Free Zone</span>'
        : `<span style="color:#fbbf24;font-weight:700;">⚠️ ${c.nearbyHazardCount} active hazard(s) nearby</span>`;

      const km = (c.distanceMeters / 1000).toFixed(1);
      const safeName = this.escapeHtml(c.name);
      const safeType = this.escapeHtml(c.type);
      const safeCity = this.escapeHtml(c.city);
      const safeContact = this.escapeHtml(c.contactNumber);
      L.marker([c.latitude, c.longitude], { icon, title: c.name })
        .bindPopup(
          `<div style="min-width:210px;padding:10px;font-size:12px;">
            <div style="font-weight:800;font-size:13px;margin-bottom:2px;">🏥 ${safeName}</div>
            <div style="color:#94a3b8;font-size:11px;margin-bottom:6px;">${safeType} · ${safeCity} (${km} km)</div>
            <div style="margin-bottom:4px;">${statusBadge}</div>
            <div style="color:#cbd5e1;font-size:11px;">Capacity: ~${c.capacity.toLocaleString()} · Tel: ${safeContact}</div>
          </div>`,
          { className: 'flood-popup' }
        )
        .addTo(group);
    }

    this.sheltersLayer = group.addTo(this.map);
  }

  public toggleGoBagItem(id: string): void {
    const updated = this.goBagItems().map((item) =>
      item.id === id ? { ...item, checked: !item.checked } : item
    );
    this.goBagItems.set(updated);
    if (typeof window !== 'undefined' && window.localStorage) {
      try {
        window.localStorage.setItem(
          'bahaguard_gobag_v1',
          JSON.stringify(updated.filter((i) => i.checked).map((i) => i.id))
        );
      } catch {
        // Ignore storage quota errors
      }
    }
  }

  private loadGoBagChecklist(): { id: string; category: string; en: string; fil: string; checked: boolean }[] {
    const defaults = [
      { id: 'water', category: '🌊 Flood / Typhoon', en: '3-day supply of drinking water (3L/person/day) & ready-to-eat food', fil: 'Inuming tubig para sa 3 araw at ready-to-eat na pagkain' },
      { id: 'docs', category: '📄 Essentials', en: 'Waterproof pouch with valid IDs, cash, and emergency contact list', fil: 'Waterproof na lagayan ng IDs, cash, at listahan ng emergency contacts' },
      { id: 'power', category: '🔦 Power & Comms', en: 'Charged powerbank, flashlight, whistle, and extra batteries', fil: 'Powerbank na puno, flashlight, pito (whistle), at ekstrang baterya' },
      { id: 'meds', category: '🏥 Medical', en: 'First-aid kit, maintenance medicines, face masks, and alcohol', fil: 'First-aid kit, maintenance na gamot, face mask, at alcohol' },
      { id: 'fire', category: '🔥 Fire Safety', en: 'Know 2 exit routes, keep wet towel ready, never use elevators', fil: 'Alamin ang 2 labasan, maghanda ng basang tuwalya, huwag gumamit ng elevator' },
      { id: 'quake', category: '🌋 Earthquake / Landslide', en: 'Identify Drop-Cover-Hold spots & nearest safe evacuation shelter', fil: 'Alamin ang Drop-Cover-Hold spot at pinakamalapit na evacuation shelter' }
    ];

    let savedIds: string[] = [];
    if (typeof window !== 'undefined' && window.localStorage) {
      try {
        const raw = window.localStorage.getItem('bahaguard_gobag_v1');
        if (raw) savedIds = JSON.parse(raw);
      } catch {
        savedIds = [];
      }
    }

    return defaults.map((d) => ({ ...d, checked: savedIds.includes(d.id) }));
  }

  private addCommuterGpsMarker(lat: number, lng: number): void {
    if (!this.map) return;

    const gpsHtml = `
      <div class="relative flex items-center justify-center">
        <div class="absolute w-8 h-8 rounded-full bg-blue-500 animate-ping opacity-50"></div>
        <div class="relative w-5 h-5 rounded-full bg-blue-600 border-2 border-white shadow-xl flex items-center justify-center">
          <div class="w-2 h-2 rounded-full bg-white"></div>
        </div>
      </div>
    `;

    const gpsIcon = L.divIcon({
      html: gpsHtml,
      className: 'commuter-gps-pin',
      iconSize: [20, 20],
      iconAnchor: [10, 10]
    });

    L.marker([lat, lng], { icon: gpsIcon, title: 'Your Current Location' })
      .addTo(this.map)
      .bindPopup('<b class="text-slate-900 text-xs">📍 Your GPS Location</b>');
  }

  public toggleQuakesLayer(): void {
    if (!this.map) return;

    if (this.quakesEnabled()) {
      if (this.quakesLayer) {
        this.map.removeLayer(this.quakesLayer);
        this.quakesLayer = null;
      }
      this.quakesEnabled.set(false);
      this.showToast('🌋 Live earthquake feed hidden');
      return;
    }

    this.apiService
      .getRecentEarthquakes(7, 3.0)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (quakes) => {
          this.renderQuakeMarkers(quakes);
          this.quakesEnabled.set(true);
          this.showToast(`🌋 Showing ${quakes.length} recent PH earthquake(s) (7d, M3.0+)`);
        },
        error: () => this.showToast('🌋 Could not load live earthquake feed')
      });
  }

  private renderQuakeMarkers(quakes: SeismicEvent[]): void {
    if (!this.map) return;
    if (this.quakesLayer) {
      this.map.removeLayer(this.quakesLayer);
    }

    const group = L.layerGroup();
    for (const q of quakes) {
      const radius = Math.max(8, Math.min(24, q.magnitude * 3.5));
      const color = q.magnitude >= 5.5 ? '#ef4444' : q.magnitude >= 4.5 ? '#f97316' : '#a855f7';

      const safeAlert = this.escapeHtml(q.alertLevel);
      const safePlace = this.escapeHtml(q.place);
      const safeSourceUrl = this.sanitizeExternalUrl(q.sourceUrl);
      const safeTime = this.escapeHtml(new Date(q.occurredAtUtc).toLocaleString());

      L.circleMarker([q.latitude, q.longitude], {
        radius,
        color: '#ffffff',
        weight: 1.5,
        fillColor: color,
        fillOpacity: 0.7
      })
        .bindPopup(
          `<div style="min-width:210px;padding:10px;font-size:12px;">
            <div style="font-weight:800;font-size:13px;margin-bottom:2px;">🌋 M${q.magnitude.toFixed(1)} (${safeAlert})</div>
            <div style="color:#cbd5e1;font-size:11px;margin-bottom:4px;">${safePlace}</div>
            <div style="color:#94a3b8;font-size:11px;margin-bottom:6px;">Depth: ${q.depthKm} km · ${safeTime}</div>
            ${safeSourceUrl ? `<a href="${safeSourceUrl}" target="_blank" rel="noopener noreferrer" style="color:#38bdf8;font-weight:700;text-decoration:underline;">View Seismic Details ↗</a>` : ''}
          </div>`,
          { className: 'flood-popup' }
        )
        .addTo(group);
    }

    this.quakesLayer = group.addTo(this.map);
  }

  public openSosModal(): void {
    this.isSosModalOpen.set(true);
    const coords = this.geoService.currentCoords();
    this.apiService
      .getNearestSafeEvacuationCenter(coords.lat, coords.lng)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (shelter) => this.sosNearestShelter.set(shelter),
        error: () => this.sosNearestShelter.set(null)
      });
  }

  public buildSosMessage(): string {
    const coords = this.geoService.currentCoords();
    const isHelp = this.sosStatus() === 'help';
    const header = isHelp
      ? '🆘 EMERGENCY SOS — NEED ASSISTANCE'
      : '✅ SAFETY CHECK-IN — I AM SAFE';
    const who = this.sosName().trim() ? `From: ${this.sosName().trim()}\n` : '';
    const note = this.sosNote().trim() ? `Note: ${this.sosNote().trim()}\n` : '';
    const mapsLink = `https://maps.google.com/?q=${coords.lat.toFixed(5)},${coords.lng.toFixed(5)}`;
    const shelter = this.sosNearestShelter();
    const shelterLine = shelter
      ? `Nearest Safe Shelter: ${shelter.name} (${(shelter.distanceMeters / 1000).toFixed(1)} km)\n`
      : '';
    const hazardsLine = `Nearby Active Hazards: ${this.activeReports().length}\n`;

    return `${header}\n${who}${note}GPS: ${coords.lat.toFixed(5)}, ${coords.lng.toFixed(5)}\nMap: ${mapsLink}\n${shelterLine}${hazardsLine}Sent via BahaGuard AI`;
  }

  public shareSosStatus(): void {
    const text = this.buildSosMessage();
    if (typeof navigator !== 'undefined' && typeof navigator.share === 'function') {
      navigator
        .share({
          title: this.sosStatus() === 'help' ? 'SOS Emergency Location' : 'Safety Check-In',
          text
        })
        .catch(() => this.copySosStatus());
      return;
    }
    this.copySosStatus();
  }

  public copySosStatus(): void {
    const text = this.buildSosMessage();
    if (typeof navigator !== 'undefined' && navigator.clipboard) {
      navigator.clipboard.writeText(text).then(() => {
        this.showToast('📋 Safety check-in message copied!');
      });
    }
  }

  public recenterToGps(): void {
    this.geoService.requestCurrentPosition();
    const coords = this.geoService.currentCoords();
    if (this.map) {
      this.map.flyTo([coords.lat, coords.lng], 16, { duration: 1.2 });
    }
  }

  public loadNearbyReports(lat?: number, lng?: number, radiusMeters?: number): void {
    const mapCenter = this.map?.getCenter();
    const fallback = this.geoService.currentCoords();
    const queryLat = lat ?? mapCenter?.lat ?? fallback.lat;
    const queryLng = lng ?? mapCenter?.lng ?? fallback.lng;
    const queryRadius = radiusMeters ?? 5000;

    this.apiService
      .getNearbyReports({
        lat: queryLat,
        lng: queryLng,
        radiusMeters: queryRadius,
        vehicleType: this.selectedVehicle()
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (reports) => {
          this.activeReports.set(reports);
          this.renderMarkers();
        },
        error: (err) => {
          console.error('Failed to fetch nearby flood reports:', err);
        }
      });
  }

  public loadTrendingHotspots(): void {
    this.apiService
      .getTrendingHotspots(10)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (hotspots) => {
          this.trendingHotspots.set(hotspots);
        },
        error: (err) => {
          console.error('Failed to fetch trending hotspots:', err);
        }
      });
  }

  public setVehicleFilter(vehicle: VehicleType): void {
    this.selectedVehicle.set(vehicle);
    this.renderMarkers();
  }

  public jumpToPreset(preset: LandmarkPreset): void {
    this.geoService.selectPreset(preset);
    if (this.map) {
      this.map.flyTo([preset.lat, preset.lng], 15, { duration: 1.2 });
    }
    this.loadNearbyReports();
  }

  public onSearchInput(event: Event): void {
    const value = (event.target as HTMLInputElement).value;
    this.searchQuery.set(value);

    if (this.searchTimer) {
      clearTimeout(this.searchTimer);
    }

    const trimmed = value.trim();
    if (trimmed.length < 2) {
      this.searchResults.set([]);
      this.isSearchingLocation.set(false);
      return;
    }

    this.isSearchingLocation.set(true);
    this.searchTimer = setTimeout(() => {
      this.apiService
        .searchLocations(trimmed, 5)
        .pipe(takeUntilDestroyed(this.destroyRef))
        .subscribe({
          next: (results) => {
            this.searchResults.set(results);
            this.isSearchingLocation.set(false);
          },
          error: () => {
            this.searchResults.set([]);
            this.isSearchingLocation.set(false);
          }
        });
    }, 250);
  }

  public selectSearchResult(loc: LocationSearchResult): void {
    this.searchQuery.set(loc.displayName);
    this.searchResults.set([]);
    this.geoService.selectPreset({
      name: loc.displayName,
      lat: loc.latitude,
      lng: loc.longitude,
      district: loc.province ?? loc.city
    });
    if (this.map) {
      this.map.flyTo([loc.latitude, loc.longitude], 14, { duration: 1.2 });
    }
    this.loadNearbyReports();
  }

  public clearSearch(): void {
    this.searchQuery.set('');
    this.searchResults.set([]);
    this.isSearchingLocation.set(false);
  }

  public triggerNewsIngest(): void {
    if (this.isIngestingNews()) return;
    this.isIngestingNews.set(true);

    this.apiService.ingestNewsAlerts()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (result) => {
          this.isIngestingNews.set(false);
          this.loadNearbyReports();
          this.loadTrendingHotspots();
          console.log(`News Ingestion finished: ${result.newReportsCreated} new reports created, ${result.duplicatesMerged} corroborated.`);
        },
        error: (err) => {
          this.isIngestingNews.set(false);
          console.error('Failed to trigger news ingestion:', err);
        }
      });
  }

  public isOfficial(report: FloodReport | null): boolean {
    if (!report) return false;
    if (report.sourceTier === 'OfficialAgency' || report.sourceTier === 'AccreditedNews') {
      return true;
    }
    if (!report.reporterAlias) return false;
    const a = report.reporterAlias;
    return a.includes('MMDA') || a.includes('Official') || a.includes('PAGASA') || a.includes('PHIVOLCS') || a.includes('BFP') || a.includes('News') || a.includes('Bulletin') || a.includes('Disaster');
  }

  public getHazardEmoji(hazardType?: string): string {
    switch (hazardType) {
      case 'Fire': return '🔥';
      case 'Landslide': return '⛰️';
      case 'Earthquake': return '🌋';
      case 'Roadblock': return '🚧';
      default: return '🌊';
    }
  }

  public focusOnReport(report: FloodReport): void {
    if (this.map) {
      this.map.flyTo([report.latitude, report.longitude], 16, { duration: 1 });
    }
  }

  public focusOnTrendingHotspot(hotspot: FloodReport): void {
    const current = this.activeReports();
    if (!current.some((r) => r.id === hotspot.id)) {
      this.activeReports.set([hotspot, ...current]);
      this.renderMarkers();
    }
    this.focusOnReport(hotspot);
  }

  private upsertTrendingHotspot(report: FloodReport): void {
    if (!report.isTrending) return;
    const updated = [report, ...this.trendingHotspots().filter((r) => r.id !== report.id)]
      .sort((a, b) => (b.trendScore ?? 0) - (a.trendScore ?? 0))
      .slice(0, 10);
    this.trendingHotspots.set(updated);
  }

  private handleLiveReportPushed(report: FloodReport): void {
    console.log('Real-time Pin Dropped on Live Map:', report);
    this.recentBroadcast.set(report);

    // Prepend to active reports list
    const current = this.activeReports();
    this.activeReports.set([report, ...current.filter((r) => r.id !== report.id)]);

    if (report.isTrending) {
      this.upsertTrendingHotspot(report);
    }

    // Re-render map pins
    this.renderMarkers();

    // Smoothly pan to the new incident
    if (this.map) {
      this.map.panTo([report.latitude, report.longitude]);
    }
  }

  public onNewReportCreated(report: FloodReport): void {
    this.isReportModalOpen.set(false);
    this.handleLiveReportPushed(report);
  }

  public setHazardFilter(hazard: HazardType | 'All'): void {
    this.selectedHazard.set(hazard);
    this.renderMarkers();
  }

  public toggleTrendingOnly(): void {
    this.trendingOnly.set(!this.trendingOnly());
    this.renderMarkers();
  }

  public toggleDensityLayer(): void {
    this.densityEnabled.update((v) => !v);
    this.renderMarkers();
    this.showToast(this.densityEnabled() ? '🔥 Hazard density halo enabled' : '🔥 Hazard density halo hidden');
  }

  public setTimeWindow(hours: number | null): void {
    this.timeWindowHours.set(hours);
    this.renderMarkers();
    this.showToast(hours ? `⏱️ Showing incidents from last ${hours}h` : '⏱️ Showing all active incidents');
  }

  public openWeatherModal(): void {
    this.isWeatherOpen.set(true);
    this.apiService
      .getPhWeatherStatus()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (hubs) => this.phWeather.set(hubs),
        error: () => this.showToast('⛅ Could not load live PH weather telemetry')
      });
  }

  private renderMarkers(): void {
    if (!this.markersLayer) return;

    this.markersLayer.clearLayers();
    if (this.densityLayer && this.map) {
      this.map.removeLayer(this.densityLayer);
      this.densityLayer = null;
    }

    const vehicle = this.selectedVehicle();
    const hazardFilter = this.selectedHazard();
    const onlyTrending = this.trendingOnly();
    const maxAgeHours = this.timeWindowHours();
    const cutoffMs = maxAgeHours ? Date.now() - maxAgeHours * 3600 * 1000 : null;

    const filtered = this.activeReports().filter((report) => {
      const reportHazard = report.hazardType ?? 'Flood';
      if (hazardFilter !== 'All' && reportHazard !== hazardFilter) {
        return false;
      }
      if (onlyTrending && !report.isTrending) {
        return false;
      }
      if (cutoffMs !== null) {
        const createdMs = Date.parse(report.createdAt);
        if (!Number.isNaN(createdMs) && createdMs < cutoffMs) {
          return false;
        }
      }
      return true;
    });

    if (this.densityEnabled() && this.map) {
      const haloGroup = L.layerGroup();
      for (const report of filtered) {
        const sev = (report.severityLevel ?? 'Moderate').toLowerCase();
        const radius = sev === 'critical' ? 650 : sev === 'high' ? 450 : 300;
        const color = sev === 'critical' ? '#ef4444' : sev === 'high' ? '#f97316' : '#06b6d4';
        L.circle([report.latitude, report.longitude], {
          radius,
          stroke: false,
          fillColor: color,
          fillOpacity: 0.22,
          interactive: false
        }).addTo(haloGroup);
      }
      this.densityLayer = haloGroup.addTo(this.map);
    }

    filtered.forEach((report) => {
      const icon = this.createHazardPinIcon(report, vehicle);

      const marker = L.marker([report.latitude, report.longitude], { icon })
        .bindPopup(this.createPopupContent(report), {
          className: 'flood-popup',
          maxWidth: typeof window !== 'undefined' ? Math.min(window.innerWidth - 48, 320) : 300
        });

      marker.on('popupopen', (e: L.PopupEvent) => {
        const container = e.popup.getElement();
        if (!container) return;

        const confirmBtn = container.querySelector<HTMLButtonElement>('[data-action="confirm-active"]');
        const recedeBtn = container.querySelector<HTMLButtonElement>('[data-action="confirm-receding"]');
        const shareBtn = container.querySelector<HTMLButtonElement>('[data-action="copy-share"]');

        if (confirmBtn) {
          confirmBtn.onclick = () => this.confirmIncident(report, true, confirmBtn);
        }
        if (recedeBtn) {
          recedeBtn.onclick = () => this.confirmIncident(report, false, recedeBtn);
        }
        if (shareBtn) {
          shareBtn.onclick = () => this.copyShareLink(report, shareBtn);
        }
      });

      this.markersLayer?.addLayer(marker);
    });
  }

  public openFeedDrawer(): void {
    this.isFeedDrawerOpen.set(true);
    this.loadOfficialFeed();
    if (this.trustedSources().length === 0) {
      this.apiService
        .getTrustedSources()
        .pipe(takeUntilDestroyed(this.destroyRef))
        .subscribe({
          next: (sources) => this.trustedSources.set(sources),
          error: (err) => console.error('Failed to load trusted sources:', err)
        });
    }
  }

  public setFeedSourceFilter(tier: SourceTier | 'All'): void {
    this.feedSourceFilter.set(tier);
    this.loadOfficialFeed();
  }

  public loadOfficialFeed(): void {
    const tier = this.feedSourceFilter();
    this.apiService
      .getRecentOfficialAlerts(25, undefined, tier === 'All' ? undefined : tier)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (alerts) => this.officialFeed.set(alerts),
        error: (err) => console.error('Failed to load official feed:', err)
      });
  }

  public jumpToFeedAlert(alert: FloodReport): void {
    this.isFeedDrawerOpen.set(false);
    this.focusOnTrendingHotspot(alert);
  }

  public async toggleBrowserNotifications(): Promise<void> {
    if (typeof window === 'undefined' || !('Notification' in window)) {
      this.showToast('Browser notifications are not supported on this device.');
      return;
    }

    if (this.notificationsEnabled()) {
      this.notificationsEnabled.set(false);
      localStorage.setItem('bahaguard_alerts_enabled', 'false');
      this.showToast('🔕 Live browser alerts paused.');
      return;
    }

    if (Notification.permission === 'granted') {
      this.notificationsEnabled.set(true);
      localStorage.setItem('bahaguard_alerts_enabled', 'true');
      this.showToast('🔔 Live browser alerts enabled!');
      return;
    }

    if (Notification.permission === 'denied') {
      this.showToast('Notifications blocked in browser settings.');
      return;
    }

    const permission = await Notification.requestPermission();
    if (permission === 'granted') {
      this.notificationsEnabled.set(true);
      localStorage.setItem('bahaguard_alerts_enabled', 'true');
      this.showToast('🔔 Live browser alerts enabled!');
    } else {
      this.showToast('Notification permission was not granted.');
    }
  }

  private sendBrowserNotification(report: FloodReport, heading: string): void {
    if (!this.notificationsEnabled() || typeof window === 'undefined' || !('Notification' in window)) {
      return;
    }
    if (Notification.permission !== 'granted') return;

    try {
      const emoji = this.getHazardEmoji(report.hazardType);
      const title = `${emoji} ${heading}: ${report.extractedLocationName}`;
      const body = `${report.city} — ${report.rawDescription.slice(0, 110)}`;
      const notification = new Notification(title, { body, icon: 'favicon.ico' });
      notification.onclick = () => {
        window.focus();
        this.focusOnTrendingHotspot(report);
      };
    } catch {
      // Ignore notification errors in restricted contexts
    }
  }

  private confirmIncident(report: FloodReport, stillActive: boolean, buttonEl: HTMLButtonElement): void {
    buttonEl.disabled = true;
    this.apiService
      .confirmReport(report.id, { stillFlooded: stillActive })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (res) => {
          this.showToast(stillActive ? '👍 Confirmed still active!' : '✅ Marked as receding/clearing.');
          if (stillActive) {
            const updated = this.activeReports().map((r) =>
              r.id === report.id
                ? { ...r, corroborationCount: (r.corroborationCount ?? 1) + 1, status: res.status, expiresAt: res.expiresAt }
                : r
            );
            this.activeReports.set(updated);
          } else {
            this.activeReports.set(this.activeReports().filter((r) => r.id !== report.id));
          }
          this.renderMarkers();
          this.loadTrendingHotspots();
        },
        error: () => {
          buttonEl.disabled = false;
          this.showToast('Could not submit confirmation. Please try again.');
        }
      });
  }

  private copyShareLink(report: FloodReport, buttonEl: HTMLButtonElement): void {
    if (typeof window === 'undefined') return;
    const shareUrl = `${window.location.origin}/?incident=${encodeURIComponent(report.id)}`;
    navigator.clipboard?.writeText(shareUrl).then(() => {
      buttonEl.textContent = '✓ Copied!';
      this.showToast('🔗 Incident link copied to clipboard!');
      setTimeout(() => {
        buttonEl.textContent = '🔗 Share';
      }, 2000);
    }).catch(() => {
      this.showToast(shareUrl);
    });
  }

  private showToast(message: string): void {
    this.actionToast.set(message);
    setTimeout(() => {
      if (this.actionToast() === message) {
        this.actionToast.set(null);
      }
    }, 3200);
  }

  private getPinColor(report: FloodReport, vehicle: VehicleType): 'green' | 'amber' | 'red' {
    if (vehicle === 'Motorcycle') {
      return report.passableMotorcycle ? 'green' : 'red';
    }
    if (vehicle === 'Sedan') {
      return report.passableSedan ? 'green' : 'red';
    }
    if (vehicle === 'Suv') {
      return report.passableSuvJeepney ? 'green' : 'red';
    }

    // Default 'All' view: based on depth severity
    switch (report.depthCategory) {
      case 'Gutter': return 'green';
      case 'HalfTire': return 'amber';
      default: return 'red';
    }
  }

  private createHazardPinIcon(report: FloodReport, vehicle: VehicleType): L.DivIcon {
    const hazard = report.hazardType ?? 'Flood';
    let bg = 'bg-cyan-600';
    let ping = 'bg-cyan-400';
    let label = '🌊';

    if (hazard === 'Fire') {
      bg = 'bg-gradient-to-tr from-red-600 to-orange-500';
      ping = 'bg-orange-400';
      label = '🔥';
    } else if (hazard === 'Landslide') {
      bg = 'bg-amber-700';
      ping = 'bg-amber-400';
      label = '⛰️';
    } else if (hazard === 'Earthquake') {
      bg = 'bg-purple-600';
      ping = 'bg-purple-400';
      label = report.magnitude ? `M${report.magnitude.toFixed(1)}` : '🌋';
    } else if (hazard === 'Roadblock') {
      bg = 'bg-yellow-600';
      ping = 'bg-yellow-400';
      label = '🚧';
    } else {
      const color = this.getPinColor(report, vehicle);
      bg = color === 'green' ? 'bg-emerald-500' : color === 'amber' ? 'bg-amber-500' : 'bg-rose-600';
      ping = color === 'green' ? 'bg-emerald-400' : color === 'amber' ? 'bg-amber-400' : 'bg-rose-500';
      label = report.depthCategory === 'Gutter' ? '4"'
        : report.depthCategory === 'HalfTire' ? '10"'
        : report.depthCategory === 'Knee' ? '15"'
        : '⚠️';
    }

    const trendingHalo = report.isTrending
      ? '<div class="absolute w-11 h-11 rounded-full border-2 border-orange-400 animate-ping opacity-80"></div>'
      : '';

    const html = `
      <div class="relative flex items-center justify-center cursor-pointer transform hover:scale-110 transition">
        ${trendingHalo}
        <div class="absolute w-8 h-8 rounded-full ${ping} animate-ping opacity-55"></div>
        <div class="relative w-8 h-8 rounded-2xl ${bg} border-2 ${report.isTrending ? 'border-orange-300' : 'border-white'} shadow-xl flex items-center justify-center text-white text-[11px] font-black">
          ${label}
        </div>
      </div>
    `;

    return L.divIcon({
      html,
      className: 'live-flood-pin',
      iconSize: [32, 32],
      iconAnchor: [16, 16],
      popupAnchor: [0, -18]
    });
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

  private sanitizeExternalUrl(url: string | undefined | null): string | null {
    if (!url) return null;
    const trimmed = url.trim();
    if (trimmed.startsWith('https://') || trimmed.startsWith('http://')) {
      return this.escapeHtml(trimmed);
    }
    return null;
  }

  private createPopupContent(report: FloodReport): string {
    const hazard = report.hazardType ?? 'Flood';
    const safeLocation = this.escapeHtml(report.extractedLocationName);
    const safeDesc = this.escapeHtml(report.rawDescription);
    const safeSourceName = this.escapeHtml(report.sourceName || report.reporterAlias || 'Citizen Reporter');

    const photoTag = report.imageUrl
      ? `<div class="w-full h-32 overflow-hidden rounded-t-xl bg-slate-950">
           <img src="${this.escapeHtml(report.imageUrl)}" alt="Incident photo" class="w-full h-full object-cover">
         </div>`
      : '';

    // Trust Badge by SourceTier
    let trustBadge = `<span class="px-2 py-0.5 rounded text-[10px] font-semibold bg-slate-800 text-slate-300 border border-slate-700">👥 Citizen Report · ${safeSourceName}</span>`;
    if (report.sourceTier === 'OfficialAgency') {
      trustBadge = `<span class="px-2 py-0.5 rounded text-[10px] font-bold bg-emerald-500/20 text-emerald-300 border border-emerald-500/40">🏛️ Official Agency · ${safeSourceName}</span>`;
    } else if (report.sourceTier === 'AccreditedNews' || this.isOfficial(report)) {
      trustBadge = `<span class="px-2 py-0.5 rounded text-[10px] font-bold bg-cyan-500/20 text-cyan-300 border border-cyan-500/40">📰 Accredited News · ${safeSourceName}</span>`;
    }

    const trendingBadge = report.isTrending
      ? `<span class="px-1.5 py-0.5 rounded text-[9px] font-extrabold uppercase bg-orange-500/25 text-orange-300 border border-orange-500/40">🔥 Trending (${report.corroborationCount ?? 1}x)</span>`
      : (report.corroborationCount && report.corroborationCount > 1
        ? `<span class="px-1.5 py-0.5 rounded text-[9px] font-bold bg-slate-800 text-slate-300 border border-slate-700">${report.corroborationCount}x confirmed</span>`
        : '');

    let hazardPill = `${this.getHazardEmoji(hazard)} ${this.escapeHtml(hazard)}`;
    if (hazard === 'Flood') {
      hazardPill = `🌊 ${this.escapeHtml(report.depthCategory)} (${report.estimatedDepthInches}")`;
    } else if (hazard === 'Fire' && report.fireAlarmLevel) {
      hazardPill = `🔥 Fire · ${this.escapeHtml(report.fireAlarmLevel)}`;
    } else if (hazard === 'Earthquake' && report.magnitude) {
      hazardPill = `🌋 Quake · M${report.magnitude.toFixed(1)}`;
    }

    const safeLink = this.sanitizeExternalUrl(report.sourceUrl);
    const sourceLinkHtml = safeLink
      ? `<a href="${safeLink}" target="_blank" rel="noopener noreferrer" class="mt-2 inline-flex items-center gap-1 text-[11px] font-semibold text-cyan-400 hover:text-cyan-300 underline">Read Original Report ↗</a>`
      : '';

    const roadStatusHtml = hazard === 'Flood'
      ? `<div class="mt-3 pt-2 border-t border-slate-800 space-y-1">
          <div class="flex justify-between items-center text-[11px]">
            <span>🏍️ Motorcycle:</span>
            <span class="${report.passableMotorcycle ? 'text-emerald-400 font-bold' : 'text-rose-400 font-bold'}">
              ${report.passableMotorcycle ? 'Passable' : 'Hazard'}
            </span>
          </div>
          <div class="flex justify-between items-center text-[11px]">
            <span>🚗 Sedan:</span>
            <span class="${report.passableSedan ? 'text-emerald-400 font-bold' : 'text-rose-400 font-bold'}">
              ${report.passableSedan ? 'Passable' : 'Submerged'}
            </span>
          </div>
          <div class="flex justify-between items-center text-[11px]">
            <span>🚙 SUV / Jeepney:</span>
            <span class="${report.passableSuvJeepney ? 'text-emerald-400 font-bold' : 'text-rose-400 font-bold'}">
              ${report.passableSuvJeepney ? 'Passable' : 'Submerged'}
            </span>
          </div>
        </div>`
      : `<div class="mt-3 pt-2 border-t border-slate-800 flex items-center justify-between text-[11px]">
          <span>Severity: <b class="text-amber-300">${this.escapeHtml(report.severityLevel ?? 'Moderate')}</b></span>
          <span class="${report.isRoadBlocked ? 'text-rose-400 font-bold' : 'text-emerald-400 font-bold'}">
            ${report.isRoadBlocked ? '🚧 Road Blocked' : '✅ Roads Open'}
          </span>
        </div>`;

    const actionBarHtml = `
      <div class="mt-3 pt-2 border-t border-slate-800 flex items-center gap-1.5">
        <button type="button" data-action="confirm-active" class="flex-1 px-2 py-1 rounded-lg bg-cyan-500/15 hover:bg-cyan-500/30 text-cyan-300 border border-cyan-500/30 text-[10px] font-bold transition">
          👍 Still Active
        </button>
        <button type="button" data-action="confirm-receding" class="flex-1 px-2 py-1 rounded-lg bg-emerald-500/15 hover:bg-emerald-500/30 text-emerald-300 border border-emerald-500/30 text-[10px] font-bold transition">
          ✅ Clearing
        </button>
        <button type="button" data-action="copy-share" class="px-2 py-1 rounded-lg bg-slate-800 hover:bg-slate-700 text-slate-200 border border-slate-700 text-[10px] font-semibold transition">
          🔗 Share
        </button>
      </div>
    `;

    return `
      <div class="p-4 bg-slate-900 text-slate-100 rounded-2xl text-xs max-w-xs">
        ${photoTag}
        <div class="mt-2 flex flex-wrap items-center justify-between gap-1">
          <span class="px-2 py-0.5 rounded text-[10px] font-bold uppercase bg-slate-800 text-cyan-400 border border-slate-700">
            ${hazardPill}
          </span>
          ${trendingBadge}
        </div>

        <div class="mt-1.5 flex flex-wrap items-center gap-1">
          ${trustBadge}
        </div>

        <h4 class="mt-2 font-bold text-white text-sm leading-snug">${safeLocation}</h4>
        <p class="mt-1 text-slate-300 italic whitespace-pre-line">"${safeDesc}"</p>
        ${sourceLinkHtml}
        ${roadStatusHtml}
        ${actionBarHtml}
      </div>
    `;
  }
}
