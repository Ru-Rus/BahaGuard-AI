# BahaGuard AI

[![CI](https://github.com/Ru-Rus/BahaGuard-AI/actions/workflows/ci.yml/badge.svg)](https://github.com/Ru-Rus/BahaGuard-AI/actions/workflows/ci.yml)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?style=flat-square&logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Angular 22](https://img.shields.io/badge/Angular-22-DD0031?style=flat-square&logo=angular&logoColor=white)](https://angular.dev/)
[![SQL Server 2022](https://img.shields.io/badge/SQL%20Server-2022-CC2927?style=flat-square&logo=microsoftsqlserver&logoColor=white)](https://www.microsoft.com/en-us/sql-server)
[![Docker Compose](https://img.shields.io/badge/Docker-Compose-2496ED?style=flat-square&logo=docker&logoColor=white)](https://docs.docker.com/compose/)
[![License: MIT](https://img.shields.io/badge/License-MIT-10B981?style=flat-square)](./LICENSE)

**BahaGuard AI** is a full-stack **nationwide Philippine multi-hazard incident intelligence and property risk auditing platform**. It unifies real-time alerts for **Flood (Baha)**, **Fire (Sunog)**, **Landslide (Pagguho ng Lupa)**, **Earthquake (Lindol / PHIVOLCS)**, and **Roadblocks / Fallen Trees** — powered by **strictly credible official agencies & accredited Philippine news outlets**, **trending-location spike detection**, **Google Gemini 2.5 Flash** AI analysis, and **clearly badged citizen reports** on an interactive Leaflet map.

---

## Problem Statement

During typhoons, Habagat monsoon rains, fires, earthquakes, and landslides across the Philippines, actionable emergency information is fragmented across agency advisories, news feeds, and social media. BahaGuard AI unifies:
1. **Verified Official & Accredited News Ingestion** with strict publisher domain allowlisting, SHA-256 article deduplication, and hazard-aware 250 m spatial deduplication,
2. **Trending Place & Spike Detection** that automatically surfaces high-activity hotspots when multiple credible sources or citizen confirmations spike for an area,
3. **Crowdsourced Multi-Hazard Reports** with magic-byte validated photo uploads, Taglish/English Gemini Vision analysis, and community corroboration (`Still Active` / `Receding`),
4. **Nationwide Philippine Geocoding & Multi-Hazard Property Risk Auditing** across Metro Manila, Luzon, Visayas, and Mindanao.

---

## System Architecture

```mermaid
flowchart LR
  subgraph Client["Frontend (Angular 22 + Tailwind 4 + Leaflet + PWA)"]
    UI["Multi-Hazard Live Map, Trending Bar & Live Feed Drawer"]
    Auditor["Multi-Hazard Property Risk Auditor"]
    SRClient["SignalR Client & Browser Notifications"]
  end

  subgraph API["Backend (.NET 10 Clean Architecture)"]
    Controllers["REST Controllers\n(Reports, NewsAlerts, Locations, PropertyAudit)"]
    Security["Rate Limiters, AdminApiKey\n& Magic-Byte Validator"]
    Hub["SignalR Hub\n(/hubs/flood-alerts)"]
    Worker["Background RSS Ingestion Worker"]
    Allowlist["TrustedSourceRegistry\n(Official Agencies & Accredited News)"]
    Gemini["Gemini 2.5 Flash Multi-Hazard\nAnalyzer & Extractor"]
    Trending["TrendingScoreCalculator"]
    Geo["PhGeocodingService\n(PH Gazetteer + Nominatim)"]
  end

  subgraph External["External & Data"]
    DB[("SQL Server 2022\n(EF Core 10 + Spatial)")]
    RSS["Multi-Hazard PH RSS Feeds"]
    AI["Google Gemini API\n(gemini-2.5-flash)"]
    OSM["OpenStreetMap Nominatim (PH)"]
  end

  UI -->|REST /api/*| Security --> Controllers
  Auditor -->|REST /api/property-audit| Controllers
  SRClient <-->|WebSocket| Hub
  Controllers --> DB
  Controllers --> Gemini --> AI
  Controllers --> Geo --> OSM
  Controllers --> Trending
  Controllers --> Hub
  Worker --> RSS --> Allowlist --> Gemini --> Trending --> DB
  Worker --> Hub
```

### Clean Architecture Layers (`backend/src/`)
- **`BahaGuard.Domain`** — Core entities (`FloodReport`, `IngestedArticle`) and enums (`HazardType`, `SeverityLevel`, `SourceTier`, `DepthCategory`, `ReportStatus`, `VehicleType`).
- **`BahaGuard.Application`** — DTOs, service interfaces, `FloodReportService`, and `TrendingScoreCalculator`.
- **`BahaGuard.Infrastructure`** — EF Core 10 + SQL Server spatial persistence, `TrustedSourceRegistry`, `PhGeocodingService`, Google Gemini multi-hazard analyzers (`GeminiFloodAnalyzer`, `NewsFloodExtractor`, `TaglishNormalizer`), RSS feed reader, and background workers.
- **`BahaGuard.Api`** — ASP.NET Core controllers (`Reports`, `NewsAlerts`, `Locations`, `PropertyAudit`), SignalR `FloodAlertHub`, `AdminApiKeyAttribute`, `ImageUploadValidator`, OpenAPI/Swagger UI, rate limiting (`ReportsPostPolicy`, `NewsIngestPolicy`), and security headers.

---

## Key Features

- **5 Nationwide Philippine Hazard Types:** Track **Flood (Baha)**, **Fire (Sunog)** with BFP alarm levels, **Landslide**, **Earthquake** with PHIVOLCS magnitudes, and **Roadblocks / Fallen Trees** with distinct color-coded Leaflet markers and marker clustering.
- **Credible & Accredited Sources Only:** `TrustedSourceRegistry` enforces strict domain/publisher allowlisting (including Google News `<source url="...">` verification) across:
  - **Tier 1 — Official PH Agencies:** DOST-PAGASA, MMDA, DOST-PHIVOLCS, NDRRMC, BFP, MGB, DPWH, DepEd, PIA, PNA, Official Gazette, and `.gov.ph` LGU domains.
  - **Tier 2 — Accredited PH News:** GMA Integrated News, ABS-CBN News, Philippine Daily Inquirer, Philstar, Rappler, Manila Bulletin, SunStar, The Manila Times, and News5/TV5.
  - **Tier 3 — Citizen Reports:** Clearly separated via **Trust Badges** (`🏛️ Official Agency`, `📰 Accredited News`, `👥 Citizen Report`).
- **Trending Place & Spike Detection:** `TrendingScoreCalculator` scores corroboration velocity, source tier, severity, and freshness decay — promoting hotspots to a live **🔥 Trending Now** map bar and pushing real-time SignalR `ReceiveTrendingAlert` notifications.
- **Interactive Map Popups, Live Feed & Emergency Utility:** Confirm incidents (`Still Active` / `Receding`) right from map popups, copy shareable deep-links (`/?incident=<id>`), browse the **Live Verified Feed & Accredited Sources** drawer, opt into native browser notifications, and dial **PH Emergency Hotlines** (`911`, BFP, NDRRMC, MMDA `136`, Red Cross `143`, PHIVOLCS).
- **Nationwide Geocoding & Multi-Hazard Property Auditor:** Search any Philippine city, highway, or barangay (`GET /api/locations/search`) and audit any address against 5-hazard historical risk scores (`GET /api/property-audit`).
- **Production Hardening & PWA:** Constant-time `X-Admin-Api-Key` protection + `NewsIngestPolicy` (5 req/min) on manual ingestion, JPEG/PNG/WEBP magic-byte upload validation, rich `/api/health` telemetry, and an installable PWA `manifest.webmanifest`.

---

## Quick Start (Docker Compose)

```bash
# 1. Clone the repository
git clone https://github.com/Ru-Rus/BahaGuard-AI.git
cd BahaGuard-AI

# 2. Copy the environment template and set your keys
cp .env.example .env

# 3. Start all services
docker compose up --build
```

Once running:
- **Frontend (Angular + Nginx):** `http://localhost:4200`
- **Backend API:** `http://localhost:5000`
- **Swagger UI (OpenAPI):** `http://localhost:5000/swagger`
- **OpenAPI Spec JSON:** `http://localhost:5000/openapi/v1.json`

---

## Environment Variables

See [`.env.example`](./.env.example) for the complete template:

| Variable | Description | Default / Example |
| :--- | :--- | :--- |
| `MSSQL_SA_PASSWORD` | SQL Server `sa` password (used by Docker Compose) | `YourStrong@Password123!` |
| `ASPNETCORE_ENVIRONMENT` | ASP.NET Core runtime environment (`Development` enables Swagger UI) | `Development` |
| `ConnectionStrings__DefaultConnection` | SQL Server connection string | `Server=sqlserver,1433;Database=BahaGuardDb;...` |
| `GEMINI_API_KEY` | Google Gemini API key from [Google AI Studio](https://aistudio.google.com/app/apikey) | *(optional; falls back cleanly to local NLP)* |
| `Gemini__Model` | Gemini model name | `gemini-2.5-flash` |
| `Gemini__TimeoutSeconds` | HTTP timeout for Gemini requests | `30` |
| `NewsFeeds__PollIntervalMinutes` | RSS ingestion polling interval | `10` |
| `NewsFeeds__AutoIngestionEnabled` | Toggle background RSS polling | `true` |
| `NewsFeeds__EnforceTrustedSourcesOnly` | Reject non-accredited/unverified RSS domains | `true` |
| `ADMIN_API_KEY` | Optional production API key required via `X-Admin-Api-Key` on admin ingestion & moderation endpoints | *(unset in Development)* |
| `DISCORD_WEBHOOK_URL` | Optional Discord webhook URL for live Trending & Official Agency disaster alerts | *(optional)* |
| `TELEGRAM_BOT_TOKEN` / `TELEGRAM_CHAT_ID` | Optional Telegram Bot API token & target chat/channel for outbound disaster alerts | *(optional)* |

---

## API Overview

| Method | Endpoint | Description |
| :--- | :--- | :--- |
| `POST` | `/api/reports` | Submit a multi-hazard report (JSON or multipart with magic-byte validated photo; rate-limited) |
| `GET` | `/api/reports/nearby` | Query active reports near lat/lng with optional `hazardType`, `sourceTier`, and `vehicleType` filters |
| `GET` | `/api/reports/trending` | Retrieve top active trending hotspots (alias: `/api/incidents/trending`) |
| `GET` | `/api/incidents/summary` | Live nationwide active incident totals grouped by hazard type and source tier |
| `GET` | `/api/incidents/analytics` | 7-day / 30-day incident trends, top affected PH cities, and verified source ratio |
| `GET` | `/api/incidents/export.geojson` | Open Data RFC 7946 GeoJSON feed for LGU DRRMOs, QGIS, and ArcGIS |
| `GET` | `/api/incidents/export.csv` | Open Data CSV download of active multi-hazard incidents |
| `POST` | `/api/routes/check` | Check a commuter route (OSRM polyline or direct corridor) for blocking hazards by vehicle type |
| `GET` | `/api/evacuation-centers/nearby` | List nearby PH LGU & regional evacuation shelters with real-time 400m hazard safety checks |
| `GET` | `/api/evacuation-centers/nearest-safe` | Locate the closest hazard-free evacuation shelter to user coordinates |
| `GET` | `/api/seismic/recent` | Live recent Philippine earthquakes (`Lat 4.5..21.5, Lng 116.0..127.0`) from USGS GeoJSON (cached 5m) |
| `GET` | `/api/weather/ph-status` | Live rainfall, wind & PAGASA-style warning levels across 6 PH regional hubs (cached 10m) |
| `GET` | `/api/advisories/official` | Live official PH agency disaster advisories (PAGASA, NDRRMC, PHIVOLCS, MMDA, BFP, MGB) |
| `GET/POST` | `/api/help-board` | SQL Server-persisted Community Relief & Rescue Board with live SignalR updates (`POST /{id}/resolve`, `DELETE /{id}`) |
| `GET` | `/api/reports/{id}` | Retrieve a specific incident report by ID |
| `POST` | `/api/reports/{id}/confirm` | Confirm (`Still Active`) or mark (`Receding`) an incident and recalculate trending score |
| `GET` | `/api/reports/active` | Admin moderation list of active nationwide incidents (`X-Admin-Api-Key`) |
| `POST` | `/api/reports/{id}/dismiss` | Admin moderation dismissal of false/spam reports (`X-Admin-Api-Key`) |
| `POST` | `/api/newsalerts/ingest` | Trigger on-demand accredited RSS ingestion (`X-Admin-Api-Key` + `NewsIngestPolicy` rate-limited) |
| `POST` | `/api/newsalerts/ingest-text` | Ingest a direct official advisory payload (`X-Admin-Api-Key` + `NewsIngestPolicy` rate-limited) |
| `GET` | `/api/newsalerts/recent` | List recent official/accredited alerts with optional `hazardType` and `sourceTier` filters |
| `GET` | `/api/newsalerts/sources` | List all accredited Philippine agencies and news outlets in the allowlist |
| `GET` | `/api/locations/search` | Search nationwide Philippine cities, highways, and barangays |
| `GET` | `/api/property-audit` | Run a 5-hazard property & area risk audit for any Philippine address |
| `GET` | `/api/health` | Operational liveness & readiness telemetry (DB, active reports, article cache, Gemini status) |
| `WS` | `/hubs/flood-alerts` | SignalR hub pushing `ReceiveNewFloodReport`, `ReceiveReportStatusUpdate`, `ReceiveTrendingAlert`, and `ReceiveHelpBoardUpdate` |

### Frontend Routes
- `/` — Live Multi-Hazard Map (with RainViewer Radar, Basemap Switcher, Evacuation Shelters, Live Quakes, Hazard Density Halo, Time-Window Filter, Official PH Advisory Ticker, PH Weather Telemetry, Family SOS Check-In, My Places Watchlist, EN/FIL Toggle, Offline Go-Bag Checklist, and `/?embed=1` iframe mode)
- `/route-check` — Commuter Safe Route Checker (OSRM Philippine road routing + vehicle passability scan)
- `/audit` — Nationwide Multi-Hazard Property & Area Risk Auditor (with printable PDF export)
- `/analytics` — Nationwide Incident Analytics & Open Data Exports (GeoJSON, CSV, printable DRRMO PDF report, `<iframe>` embed)
- `/help-board` — Real-Time Community Relief, Rescue & Shelter Assistance Board
- `/admin` — Admin & Operations Console (health telemetry, manual RSS/bulletin ingest, moderation)

---

## Local Development & Testing

### Backend (.NET 10)
```bash
cd backend
dotnet restore
dotnet test
dotnet run --project src/BahaGuard.Api
```

The backend test suite (`backend/tests/BahaGuard.UnitTests`) includes **83 unit and integration tests** covering domain entities, multi-hazard classification, trusted source allowlisting, SHA-256 article deduplication, trending velocity scoring, nationwide PH geocoding, property audits, evacuation shelters, OSRM multi-segment route checking, Discord/Telegram alert webhooks, analytics & open-data exports, live PH seismic & weather telemetry, official agency advisories, SQL Server Help Board persistence, magic-byte upload validation, and end-to-end `WebApplicationFactory` API integration tests.

### Frontend (Angular 22)
```bash
cd frontend
npm ci
npm test
npm start
```

---

## License

Licensed under the [MIT License](./LICENSE).
