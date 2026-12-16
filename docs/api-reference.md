# YuktiraERP API Reference (`3.2.0`)

- **Interactive OpenAPI**: `/swagger` (port 5000)
- **GraphQL**: `POST /api/graphql` (`[UsePaging(MaxPageSize = 200)]`, tenant-filtered)
- **AsyncAPI 3.0 Event Catalog**: `GET /api/v1/platform/asyncapi.json`
- **API Versioning Headers**: `X-API-Version: 3.2`; legacy unversioned `/api/*` routes emit RFC 8594 `Deprecation` and `Sunset` headers.

## Key Endpoint Groups
- **Auth, SSO, SCIM & MFA**: `/api/auth/*`, `/api/v1/sso/*`, `/scim/v2/Users`, `/api/v1/auth/mfa/*`, `/api/v1/auth/step-up`
- **Security & GDPR**: `/api/v1/security/org-rules`, `/oauth/token`, `/api/v1/gdpr/*`
- **Finance Depth (`FI`/`CO`)**: `/api/v1/fi/ledgers/*`, `/api/v1/fi/bank-statements/*`, `/api/v1/fi/ifrs15/*`, `/api/v1/fi/ifrs16/*`, `/api/v1/fi/assets/events`, `/api/v1/fi/treasury/*`, `/api/v1/fi/close-cockpit/*`, `/api/v1/fi/statutory/*`
- **Commercial (`SD`/`MM`) & Supplier Portal**: `/api/v1/commercial/*`, `/api/v1/supplier-portal/*`
- **Manufacturing & Logistics (`PP`/`WM`/`QM`)**: `/api/v1/mfg/*`
- **HR, Payroll, CRM & Analytics**: `/api/v1/phase7/*`
- **Platform, EDI & i18n**: `/api/v1/platform/*`
- **Operations & STMS**: `/api/v1/admin/transports/*`, `/api/v1/admin/tenants/*`
