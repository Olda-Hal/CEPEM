# Centrum Preventivni medicíny System

Microservice-based medical platform built with .NET, React, and Python AI service.

## Architecture

- Backend: .NET 8 Web API microservices
- Frontend: React with TypeScript
- Database: MySQL with Entity Framework Core
- Deployment: Docker containers

## Quick Start

```bash
git clone <repository-url>
cd CEPEM
docker compose up --build
```

## Services

- Frontend: http://localhost:3000
- Healthcare API: http://localhost:5000
- Database API: http://localhost:5001

## Project Structure

```
backend/
├── HealthcareAPI/    # Main API service
├── DatabaseAPI/      # Database operations
frontend/             # React application
deploy/ansible/       # Ansible deployment, nginx and staging refresh
docs/CI-CD.md         # CI/CD, staging and operations guide
```

## CI/CD

- `main` → production (GitHub Actions + manual approval)
- `development` → staging (automatic)
- Images are built and scanned in CI and pulled from GHCR
- Staging is a weekly clone of the production database with development
  migrations applied

See [docs/CI-CD.md](docs/CI-CD.md) for secrets, first-time setup, staging
refresh and rollback.

