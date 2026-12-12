import { inject, Injectable } from '@angular/core';
import { HttpClient, HttpHeaders, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  ConfirmReportRequest,
  ConfirmReportResponse,
  CreateHelpRequest,
  CreateReportRequest,
  EvacuationCenter,
  FloodReport,
  HelpRequest,
  IncidentAnalytics,
  IncidentSummary,
  LocationSearchResult,
  NearbyReportsQuery,
  NewsIngestionResult,
  OfficialAdvisory,
  PropertyAuditResponse,
  RegionalWeather,
  RouteCheckRequest,
  RouteCheckResponse,
  SeismicEvent,
  SystemHealthTelemetry,
  TrustedSource
} from '../models/flood-report.model';

@Injectable({
  providedIn: 'root'
})
export class FloodApiService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = environment.apiUrl;

  getNearbyReports(query: NearbyReportsQuery): Observable<FloodReport[]> {
    let params = new HttpParams()
      .set('lat', query.lat.toString())
      .set('lng', query.lng.toString())
      .set('radiusMeters', (query.radiusMeters ?? 2500).toString());

    if (query.vehicleType && query.vehicleType !== 'All') {
      params = params.set('vehicleType', query.vehicleType.toLowerCase());
    }
    if (query.hazardType && query.hazardType !== 'All') {
      params = params.set('hazardType', query.hazardType);
    }
    if (query.sourceTier && query.sourceTier !== 'All') {
      params = params.set('sourceTier', query.sourceTier);
    }

    return this.http.get<FloodReport[]>(`${this.baseUrl}/reports/nearby`, { params });
  }

  getReportById(id: string): Observable<FloodReport> {
    return this.http.get<FloodReport>(`${this.baseUrl}/reports/${id}`);
  }

  submitReport(request: CreateReportRequest): Observable<FloodReport> {
    const formData = new FormData();
    formData.append('RawDescription', request.rawDescription);
    formData.append('Latitude', request.latitude.toString());
    formData.append('Longitude', request.longitude.toString());

    if (request.reporterAlias) {
      formData.append('ReporterAlias', request.reporterAlias);
    }
    if (request.barangay) {
      formData.append('Barangay', request.barangay);
    }
    if (request.city) {
      formData.append('City', request.city);
    }
    if (request.hazardType) {
      formData.append('HazardType', request.hazardType);
    }
    if (request.fireAlarmLevel) {
      formData.append('FireAlarmLevel', request.fireAlarmLevel);
    }
    if (request.isRoadBlocked !== undefined) {
      formData.append('IsRoadBlocked', String(request.isRoadBlocked));
    }
    if (request.photo) {
      formData.append('Photo', request.photo, request.photo.name);
    }

    return this.http.post<FloodReport>(`${this.baseUrl}/reports`, formData);
  }

  confirmReport(id: string, request: ConfirmReportRequest): Observable<ConfirmReportResponse> {
    return this.http.post<ConfirmReportResponse>(`${this.baseUrl}/reports/${id}/confirm`, request);
  }

  getPropertyAudit(address: string, lat?: number, lng?: number, radiusMeters: number = 500): Observable<PropertyAuditResponse> {
    let params = new HttpParams()
      .set('address', address)
      .set('radiusMeters', radiusMeters.toString());

    if (lat !== undefined && lng !== undefined) {
      params = params.set('lat', lat.toString()).set('lng', lng.toString());
    }
    return this.http.get<PropertyAuditResponse>(`${this.baseUrl}/property-audit`, { params });
  }

  ingestNewsAlerts(adminKey?: string): Observable<NewsIngestionResult> {
    const headers = adminKey ? new HttpHeaders({ 'X-Admin-Api-Key': adminKey }) : undefined;
    return this.http.post<NewsIngestionResult>(`${this.baseUrl}/newsalerts/ingest`, {}, { headers });
  }

  ingestDirectAlert(rawText: string, source: string, adminKey?: string): Observable<FloodReport> {
    const headers = adminKey ? new HttpHeaders({ 'X-Admin-Api-Key': adminKey }) : undefined;
    return this.http.post<FloodReport>(
      `${this.baseUrl}/newsalerts/ingest-text`,
      { rawText, source },
      { headers }
    );
  }

  getRecentOfficialAlerts(limit: number = 20, hazardType?: string, sourceTier?: string): Observable<FloodReport[]> {
    let params = new HttpParams().set('limit', limit.toString());
    if (hazardType && hazardType !== 'All') {
      params = params.set('hazardType', hazardType);
    }
    if (sourceTier && sourceTier !== 'All') {
      params = params.set('sourceTier', sourceTier);
    }
    return this.http.get<FloodReport[]>(`${this.baseUrl}/newsalerts/recent`, { params });
  }

  getTrustedSources(): Observable<TrustedSource[]> {
    return this.http.get<TrustedSource[]>(`${this.baseUrl}/newsalerts/sources`);
  }

  getTrendingHotspots(limit: number = 10, hazardType?: string, city?: string): Observable<FloodReport[]> {
    let params = new HttpParams().set('limit', limit.toString());
    if (hazardType && hazardType !== 'All') {
      params = params.set('hazardType', hazardType);
    }
    if (city) {
      params = params.set('city', city);
    }
    return this.http.get<FloodReport[]>(`${this.baseUrl}/reports/trending`, { params });
  }

  searchLocations(query: string, limit: number = 5): Observable<LocationSearchResult[]> {
    const params = new HttpParams()
      .set('q', query)
      .set('limit', limit.toString());
    return this.http.get<LocationSearchResult[]>(`${this.baseUrl}/locations/search`, { params });
  }

  getIncidentSummary(): Observable<IncidentSummary> {
    return this.http.get<IncidentSummary>(`${this.baseUrl}/incidents/summary`);
  }

  checkRoute(request: RouteCheckRequest): Observable<RouteCheckResponse> {
    return this.http.post<RouteCheckResponse>(`${this.baseUrl}/routes/check`, request);
  }

  getSystemHealth(): Observable<SystemHealthTelemetry> {
    return this.http.get<SystemHealthTelemetry>(`${this.baseUrl}/health`);
  }

  getActiveReportsAdmin(adminKey: string, limit: number = 100): Observable<FloodReport[]> {
    const headers = new HttpHeaders({ 'X-Admin-Api-Key': adminKey });
    const params = new HttpParams().set('limit', limit.toString());
    return this.http.get<FloodReport[]>(`${this.baseUrl}/reports/active`, { headers, params });
  }

  dismissReportAdmin(id: string, adminKey: string): Observable<ConfirmReportResponse> {
    const headers = new HttpHeaders({ 'X-Admin-Api-Key': adminKey });
    return this.http.post<ConfirmReportResponse>(`${this.baseUrl}/reports/${id}/dismiss`, {}, { headers });
  }

  getNearbyEvacuationCenters(
    lat: number,
    lng: number,
    radiusMeters: number = 25000,
    onlyHazardFree: boolean = false
  ): Observable<EvacuationCenter[]> {
    const params = new HttpParams()
      .set('lat', lat.toString())
      .set('lng', lng.toString())
      .set('radiusMeters', radiusMeters.toString())
      .set('onlyHazardFree', String(onlyHazardFree));
    return this.http.get<EvacuationCenter[]>(`${this.baseUrl}/evacuation-centers/nearby`, { params });
  }

  getNearestSafeEvacuationCenter(lat: number, lng: number): Observable<EvacuationCenter> {
    const params = new HttpParams()
      .set('lat', lat.toString())
      .set('lng', lng.toString());
    return this.http.get<EvacuationCenter>(`${this.baseUrl}/evacuation-centers/nearest-safe`, { params });
  }

  getIncidentAnalytics(days: number = 7): Observable<IncidentAnalytics> {
    const params = new HttpParams().set('days', days.toString());
    return this.http.get<IncidentAnalytics>(`${this.baseUrl}/incidents/analytics`, { params });
  }

  getGeoJsonExportUrl(hazardType?: string): string {
    const query = hazardType && hazardType !== 'All' ? `?hazardType=${encodeURIComponent(hazardType)}` : '';
    return `${this.baseUrl}/incidents/export.geojson${query}`;
  }

  getCsvExportUrl(hazardType?: string): string {
    const query = hazardType && hazardType !== 'All' ? `?hazardType=${encodeURIComponent(hazardType)}` : '';
    return `${this.baseUrl}/incidents/export.csv${query}`;
  }

  getRecentEarthquakes(days: number = 7, minMagnitude: number = 3.0): Observable<SeismicEvent[]> {
    const params = new HttpParams()
      .set('days', days.toString())
      .set('minMagnitude', minMagnitude.toString());
    return this.http.get<SeismicEvent[]>(`${this.baseUrl}/seismic/recent`, { params });
  }

  getPhWeatherStatus(): Observable<RegionalWeather[]> {
    return this.http.get<RegionalWeather[]>(`${this.baseUrl}/weather/ph-status`);
  }

  getHelpBoard(category?: string, city?: string): Observable<HelpRequest[]> {
    let params = new HttpParams();
    if (category && category !== 'All') {
      params = params.set('category', category);
    }
    if (city && city.trim()) {
      params = params.set('city', city.trim());
    }
    return this.http.get<HelpRequest[]>(`${this.baseUrl}/help-board`, { params });
  }

  createHelpRequest(request: CreateHelpRequest): Observable<HelpRequest> {
    return this.http.post<HelpRequest>(`${this.baseUrl}/help-board`, request);
  }

  resolveHelpRequest(id: string): Observable<HelpRequest> {
    return this.http.post<HelpRequest>(`${this.baseUrl}/help-board/${id}/resolve`, {});
  }

  getOfficialAdvisories(limit: number = 10): Observable<OfficialAdvisory[]> {
    const params = new HttpParams().set('limit', limit.toString());
    return this.http.get<OfficialAdvisory[]>(`${this.baseUrl}/advisories/official`, { params });
  }
}
