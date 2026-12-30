export type VehicleType = 'All' | 'Motorcycle' | 'Sedan' | 'Suv';

export type HazardType = 'Flood' | 'Fire' | 'Landslide' | 'Earthquake' | 'Roadblock';

export type SeverityLevel = 'Low' | 'Moderate' | 'High' | 'Critical';

export type SourceTier = 'OfficialAgency' | 'AccreditedNews' | 'CitizenReport';

export type DepthCategory = 'Dry' | 'Gutter' | 'HalfTire' | 'Knee' | 'Waist' | 'ChestPlus';

export interface Passability {
  motorcycle: boolean;
  sedan: boolean;
  suvOrJeepney: boolean;
}

export interface FloodReport {
  id: string;
  reporterAlias?: string;
  rawDescription: string;
  extractedLocationName: string;
  barangay?: string;
  city: string;
  latitude: number;
  longitude: number;
  estimatedDepthInches: number;
  depthCategory: DepthCategory;
  passableMotorcycle: boolean;
  passableSedan: boolean;
  passableSuvJeepney: boolean;
  aiConfidenceScore: number;
  imageUrl?: string;
  status: string;
  createdAt: string;
  expiresAt: string;
  distanceMeters?: number;
  hazardType?: HazardType;
  severityLevel?: SeverityLevel;
  fireAlarmLevel?: string;
  magnitude?: number;
  isRoadBlocked?: boolean;
  sourceTier?: SourceTier;
  sourceName?: string;
  sourceDomain?: string;
  sourceUrl?: string;
  corroborationCount?: number;
  isTrending?: boolean;
  trendScore?: number;
}

export interface NearbyReportsQuery {
  lat: number;
  lng: number;
  radiusMeters?: number;
  vehicleType?: string;
  hazardType?: HazardType | 'All';
  sourceTier?: SourceTier | 'All';
}

export interface CreateReportRequest {
  rawDescription: string;
  latitude: number;
  longitude: number;
  reporterAlias?: string;
  barangay?: string;
  city?: string;
  photo?: File;
  hazardType?: HazardType;
  fireAlarmLevel?: string;
  isRoadBlocked?: boolean;
}

export interface VehicleVulnerability {
  motorcycleHighRisk: boolean;
  sedanHighRisk: boolean;
  suvHighRisk: boolean;
  parkingAdvisory: string;
}

export interface TenantDueDiligence {
  executiveSummary: string;
  groundFloorRiskAdvice: string;
  electricalAndUtilityRisk: string;
  evacuationAndAccessAdvisory: string;
}

export interface LocationSearchResult {
  displayName: string;
  city: string;
  province?: string;
  latitude: number;
  longitude: number;
  source: string;
}

export interface HazardRiskSummary {
  incidentsCount: number;
  riskScore: number;
  riskLevel: 'Low' | 'Moderate' | 'High' | 'Extreme';
}

export interface HazardRiskBreakdown {
  flood: HazardRiskSummary;
  fire: HazardRiskSummary;
  landslide: HazardRiskSummary;
  earthquake: HazardRiskSummary;
  roadblock: HazardRiskSummary;
}

export interface PropertyAuditResponse {
  address: string;
  resolvedLocationName: string;
  latitude: number;
  longitude: number;
  riskScore: number;
  riskLevel: 'Low' | 'Moderate' | 'High' | 'Extreme';
  historicalIncidentsCount: number;
  averageDepthInches: number;
  maxDepthInches: number;
  predominantDepthCategory: string;
  estimatedRecedingTimeHours: number;
  vehicleVulnerability: VehicleVulnerability;
  dueDiligenceReport: TenantDueDiligence;
  auditedAt: string;
  hazardBreakdown?: HazardRiskBreakdown;
}

export interface ConfirmReportRequest {
  stillFlooded: boolean;
  reporterAlias?: string;
}

export interface ConfirmReportResponse {
  reportId: string;
  status: string;
  expiresAt: string;
  message: string;
}

export interface TrustedSource {
  name: string;
  domain: string;
  tier: SourceTier;
  category: string;
}

export interface NewsIngestionResult {
  totalItemsPolled: number;
  floodIncidentsDetected: number;
  newReportsCreated: number;
  duplicatesMerged: number;
  itemsSkippedNonFlood: number;
  createdReports: FloodReport[];
  mergedReports: FloodReport[];
  processedAt: string;
  itemsSkippedUntrusted?: number;
  itemsSkippedAlreadyIngested?: number;
}

export interface IncidentSummary {
  totalActive: number;
  trendingCount: number;
  criticalCount: number;
  byHazardType: Record<string, number>;
  bySourceTier: Record<string, number>;
  generatedAtUtc: string;
}

export interface RouteCoordinate {
  latitude: number;
  longitude: number;
}

export interface RouteCheckRequest {
  startLatitude: number;
  startLongitude: number;
  endLatitude: number;
  endLongitude: number;
  vehicleType?: string;
  bufferMeters?: number;
  waypoints?: RouteCoordinate[];
}

export interface EvacuationCenter {
  id: string;
  name: string;
  city: string;
  region: string;
  type: string;
  latitude: number;
  longitude: number;
  capacity: number;
  contactNumber: string;
  distanceMeters: number;
  isHazardFree: boolean;
  nearbyHazardCount: number;
}

export interface RouteHazardMatch {
  report: FloodReport;
  distanceToRouteMeters: number;
  isBlocking: boolean;
  reason: string;
}

export interface RouteCheckResponse {
  isSafe: boolean;
  riskLevel: 'Safe' | 'Caution' | 'Avoid';
  summary: string;
  routeDistanceKm: number;
  bufferMeters: number;
  totalHazardsOnRoute: number;
  blockingHazardsCount: number;
  hazards: RouteHazardMatch[];
}

export interface WatchedPlace {
  id: string;
  label: string;
  city: string;
  latitude: number;
  longitude: number;
  radiusMeters: number;
}

export interface SystemHealthTelemetry {
  status: string;
  service: string;
  timestamp: string;
  database?: {
    connected: boolean;
    activeReports: number;
    lastIngestedAt?: string | null;
  };
  gemini?: {
    configured: boolean;
    model?: string;
  };
  adminAuthConfigured?: boolean;
}

export interface DailyIncidentBucket {
  date: string;
  total: number;
  flood: number;
  fire: number;
  landslide: number;
  earthquake: number;
  roadblock: number;
}

export interface CityIncidentCount {
  city: string;
  count: number;
  criticalCount: number;
}

export interface IncidentAnalytics {
  windowDays: number;
  totalIncidents: number;
  activeIncidents: number;
  verifiedPercentage: number;
  byHazardType: Record<string, number>;
  bySourceTier: Record<string, number>;
  topCities: CityIncidentCount[];
  dailyTrend: DailyIncidentBucket[];
  generatedAtUtc: string;
}

export interface SeismicEvent {
  id: string;
  title: string;
  place: string;
  magnitude: number;
  depthKm: number;
  latitude: number;
  longitude: number;
  occurredAtUtc: string;
  source: string;
  sourceUrl?: string;
  alertLevel: string;
}

export interface RegionalWeather {
  region: string;
  city: string;
  latitude: number;
  longitude: number;
  temperatureC: number;
  precipitationMm: number;
  windKmh: number;
  rainfallAlert: string;
  updatedAtUtc: string;
}

export interface HelpRequest {
  id: string;
  category: string;
  title: string;
  details: string;
  city: string;
  contactInfo?: string;
  urgency: 'Critical' | 'High' | 'Normal';
  status: string;
  createdAtUtc: string;
  expiresAtUtc: string;
}

export interface CreateHelpRequest {
  category: string;
  title: string;
  details: string;
  city: string;
  contactInfo?: string;
  urgency?: 'Critical' | 'High' | 'Normal';
}

export interface OfficialAdvisory {
  id: string;
  agency: string;
  category: string;
  severity: string;
  title: string;
  summary: string;
  publishedAtUtc: string;
  sourceUrl?: string;
  linkedIncidentId?: string;
  latitude?: number;
  longitude?: number;
}






