# BahaGuard AI

[![CI](https://github.com/Ru-Rus/BahaGuard-AI/actions/workflows/ci.yml/badge.svg)](https://github.com/Ru-Rus/BahaGuard-AI/actions/workflows/ci.yml)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?style=flat-square&logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Angular 22](https://img.shields.io/badge/Angular-22-DD0031?style=flat-square&logo=angular&logoColor=white)](https://angular.dev/)
[![SQL Server 2022](https://img.shields.io/badge/SQL%20Server-2022-CC2927?style=flat-square&logo=microsoftsqlserver&logoColor=white)](https://www.microsoft.com/en-us/sql-server)
[![Docker Compose](https://img.shields.io/badge/Docker-Compose-2496ED?style=flat-square&logo=docker&logoColor=white)](https://docs.docker.com/compose/)
[![License: MIT](https://img.shields.io/badge/License-MIT-10B981?style=flat-square)](./LICENSE)

**BahaGuard AI** is a full-stack Philippine flood reporting, real-time alert broadcasting, and property flood-risk auditing platform. It combines crowd-sourced commuter reports, automated RSS news ingestion, and **Google Gemini** AI analysis to surface live flood conditions on an interactive Leaflet map.

---

## Problem Statement

During heavy monsoon rains and typhoons in Metro Manila and across the Philippines, actionable flood depth and passability information is scattered across news feeds and social media. BahaGuard AI unifies:
1. **Citizen flood reports** (with photo uploads and community confirmation),
2. **Automated official/news RSS feed ingestion** with AI-powered incident extraction and 250 m spatial deduplication, and
3. **Real-time map alerts** pushed directly to connected clients via SignalR.

---

## System Architecture

```mermaid
flowchart LR
  subgraph Client["Frontend (Angular 22 + Tailwind 4 + Leaflet)"]
    UI["Interactive Flood Map & Report Form"]
    SRClient["SignalR Client"]
  end

  subgraph API["Backend (.NET 10 Clean Architecture)"]
    Controllers["REST Controllers\n(Reports, NewsAlerts, PropertyAudit)"]
    RateLimit["IP Rate Limiter\n(10 req/min)"]
    Hub["SignalR Hub\n(/hubs/flood-alerts)"]
    Worker["Background RSS Ingestion Worker"]
    Gemini["Gemini Flood Analyzer\n& News Extractor"]
  end

  subgraph External["External & Data"]
    DB[("SQL Server 2022\n(EF Core 10)")]
    RSS["Google News PH RSS Feeds"]
    AI["Google Gemini API\n(gemini-2.5-flash)"]
  end

  UI -->|REST /api/*| RateLimit --> Controllers
  SRClient <-->|WebSocket| Hub
  Controllers --> DB
  Controllers --> Gemini --> AI
  Controllers --> Hub
  Worker --> RSS
  Worker --> Gemini
  Worker --> DB
  Worker --> Hub
```

### Clean Architecture Layers (`backend/src/`)
- **`BahaGuard.Domain`** — Core entities (`FloodReport`) and domain enums.
- **`BahaGuard.Application`** — DTOs, service interfaces, and business logic (`FloodReportService`, `NewsAlertIngestionService`, `PropertyAuditService`).
- **`BahaGuard.Infrastructure`** — EF Core 10 + SQL Server persistence, Google Gemini AI integration, RSS feed reader, and background ingestion worker.
- **`BahaGuard.Api`** — ASP.NET Core controllers, SignalR `FloodAlertHub`, OpenAPI/Swagger UI, IP rate limiting (`ReportsPostPolicy`), and security headers.

---

## Key Features

- **Crowd-Sourced Flood Reporting:** Submit flood reports with coordinates and optional photos (`POST /api/reports`), query nearby incidents (`GET /api/reports/nearby`), and confirm active reports (`POST /api/reports/{id}/confirm`).
- **AI Flood Analysis & News Extraction:** Uses Google Gemini (`gemini-2.5-flash`) to classify flood severity and extract structured flood incidents from Philippine news RSS feeds (with graceful fallback when `GEMINI_API_KEY` is omitted).
- **Automated RSS Ingestion + Spatial Deduplication:** Background worker polls configured RSS feeds every 10 minutes and merges duplicate incidents within a 250-meter radius.
- **Real-Time Alerts (SignalR):** Instant push broadcasts to all connected map clients via `/hubs/flood-alerts`.
- **Property Flood-Risk Audit:** Query historical/nearby flood risk for a given location (`GET /api/property-audit`).
- **Hardened API Defaults:** Per-IP fixed-window rate limiting (10 submissions/min with RFC 7807 `application/problem+json` responses), `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, and `Referrer-Policy` headers.

---

## Quick Start (Docker Compose)

The fastest way to run SQL Server, the .NET 10 API, and the Angular frontend together:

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
| `GEMINI_API_KEY` | Google Gemini API key from [Google AI Studio](https://aistudio.google.com/app/apikey) | *(optional; falls back cleanly if unset)* |
| `Gemini__Model` | Gemini model name | `gemini-2.5-flash` |
| `Gemini__TimeoutSeconds` | HTTP timeout for Gemini requests | `30` |
| `NewsFeeds__PollIntervalMinutes` | RSS ingestion polling interval | `10` |
| `NewsFeeds__AutoIngestionEnabled` | Toggle background RSS polling | `true` |

---

## API Overview

| Method | Endpoint | Description |
| :--- | :--- | :--- |
| `POST` | `/api/reports` | Submit a new flood report (JSON or multipart photo upload; rate-limited) |
| `GET` | `/api/reports/nearby` | Query flood reports near a latitude/longitude radius |
| `GET` | `/api/reports/{id}` | Retrieve a specific flood report by ID |
| `POST` | `/api/reports/{id}/confirm` | Confirm/upvote an active flood report |
| `POST` | `/api/newsalerts/ingest` | Trigger an on-demand RSS feed ingestion cycle |
| `POST` | `/api/newsalerts/ingest-text` | Ingest and analyze a direct alert text payload |
| `GET` | `/api/newsalerts/recent` | List recent official/news flood alerts |
| `GET` | `/api/property-audit` | Run a flood-risk audit for a property location |
| `WS` | `/hubs/flood-alerts` | SignalR hub for real-time flood alert broadcasts |

Interactive documentation is available at `/swagger` when running in `Development`.

---

## Local Development & Testing

### Backend (.NET 10)
```bash
cd backend
dotnet restore
dotnet test
dotnet run --project src/BahaGuard.Api
```

The test suite (`backend/tests/BahaGuard.UnitTests`) includes 8 unit and integration test suites covering domain entities, flood report services, Gemini analysis, RSS feed reading, news extraction, ingestion deduplication, property audits, and API endpoints.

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
