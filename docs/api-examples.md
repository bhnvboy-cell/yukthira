# YuktiraERP — API Examples & Integration Guide

> Moved from the root README. See also [api-reference.md](api-reference.md).

## API Examples

### Authentication
```bash
# Login
curl -X POST http://localhost:5000/api/v1/auth/login \
  -H "Content-Type: application/json" \
  -d '{"clientNumber":"1000","userId":"superadmin","password":"yuktira123","language":"EN","system":"DEV"}'

# Response: { "accessToken": "...", "refreshToken": "...", "expiresAt": "...",
#             "userProfile": { "userId": "...", "username": "superadmin", "role": "SUPER_USER",
#                              "tenantId": "...", "isSuperUser": true, "permissions": [...] } }
```

### Materials CRUD
```bash
# Create material
curl -X POST http://localhost:5000/api/v1/mm/material \
  -H "Authorization: Bearer <token>" \
  -H "Content-Type: application/json" \
  -d '{"code":"MAT-1001","name":"Raw Material A","materialType":"RAW","baseUnit":"KG"}'

# List materials
curl http://localhost:5000/api/v1/mm/material \
  -H "Authorization: Bearer <token>"

# Get by ID
curl http://localhost:5000/api/v1/mm/material/{id} \
  -H "Authorization: Bearer <token>"
```

### Webhook Integration
```bash
# Register webhook
curl -X POST http://localhost:5000/api/v1/integration/webhooks \
  -H "Authorization: Bearer <token>" \
  -H "Content-Type: application/json" \
  -d '{"name":"Order Created","eventType":"order.created","targetUrl":"https://example.com/hook"}'

# List webhooks
curl http://localhost:5000/api/v1/integration/webhooks \
  -H "Authorization: Bearer <token>"

# Dispatch event (triggers all matching webhooks)
curl -X POST http://localhost:5000/api/v1/webhook/dispatch \
  -H "Authorization: Bearer <token>" \
  -H "Content-Type: application/json" \
  -d '{"eventType":"order.created","entityType":"SalesOrder","entityId":"SO-50001"}'

# List supported event types
curl http://localhost:5000/api/v1/integration/webhooks/event-types \
  -H "Authorization: Bearer <token>"
```

### Workflow
```bash
# Start workflow instance
curl -X POST http://localhost:5000/api/v1/workflow/{workflowId}/start \
  -H "Authorization: Bearer <token>" \
  -H "Content-Type: application/json" \
  -d '{"entityName":"SalesOrder","entityId":"SO-50001","variables":{"amount":1500}}'

# Approve current node
curl -X POST http://localhost:5000/api/v1/workflow/instance/{instanceId}/approve \
  -H "Authorization: Bearer <token>" \
  -H "Content-Type: application/json" \
  -d '{"comment":"Approved","payload":{"approvedBy":"admin"}}'
```

### Security
```bash
# Get my permissions
curl http://localhost:5000/api/v1/security/my-permissions \
  -H "Authorization: Bearer <token>"

# Get permission matrix
curl http://localhost:5000/api/v1/security/permission-matrix \
  -H "Authorization: Bearer <token>"

# Detect suspicious activity
curl -X POST http://localhost:5000/api/v1/security/suspicious-activity/detect \
  -H "Authorization: Bearer <token>"

# Unlock user
curl -X POST http://localhost:5000/api/v1/security/unlock-user/{userId} \
  -H "Authorization: Bearer <token>"
```

### AI — Advanced Models
```bash
# Holt-Winters forecast
curl -X POST http://localhost:5000/api/v1/ai/holt-winters \
  -H "Authorization: Bearer <token>" \
  -H "Content-Type: application/json" \
  -d '{"historicalData":[100,110,120,130,120,115,125,135,130,140,150,145],"forecastPeriods":4,"alpha":0.3,"beta":0.1,"gamma":0.1,"seasonLength":4}'

# ARIMA forecast
curl -X POST http://localhost:5000/api/v1/ai/arima \
  -H "Authorization: Bearer <token>" \
  -H "Content-Type: application/json" \
  -d '{"historicalData":[100,110,120,130,120,115,125,135,130,140,150,145],"forecastPeriods":4,"p":1,"d":1,"q":1}'

# Anomaly detection
curl -X POST http://localhost:5000/api/v1/ai/anomalies \
  -H "Authorization: Bearer <token>" \
  -H "Content-Type: application/json" \
  -d '{"historicalData":[100,110,120,130,500,115,125,135,130,140,150,145],"method":"ZScore","threshold":2.0}'

# Forecast dashboard (combined demand + safety stock + anomalies)
curl http://localhost:5000/api/v1/ai/forecast-dashboard/{materialId} \
  -H "Authorization: Bearer <token>"
```

### AI — Vision Inspection API
```bash
# Single image inspection
curl -X POST http://localhost:5000/api/v1/vision/inspect/upload \
  -H "Authorization: Bearer <token>" \
  -F "image=@defect_sample.jpg" \
  -F "materialCode=MAT-001" \
  -F "plant=1000" \
  -F "inspectionLotNumber=IL-20260001"

# Batch inspection (multiple images)
curl -X POST http://localhost:5000/api/v1/vision/batch/upload \
  -H "Authorization: Bearer <token>" \
  -F "images=@img1.jpg" -F "images=@img2.jpg" -F "images=@img3.jpg" \
  -F "materialCode=MAT-001" \
  -F "plant=1000" \
  -F "inspectionLotNumber=IL-20260001"

# Train custom vision model
curl -X POST http://localhost:5000/api/v1/vision/train \
  -H "Authorization: Bearer <token>" \
  -H "Content-Type: application/json" \
  -d '{"modelName":"defect-detector-v2","label":"scratch","maxEpochs":50,"learningRate":0.001,"validationSplit":0.2}'

# Evaluate model accuracy
curl -X POST http://localhost:5000/api/v1/vision/evaluate \
  -H "Authorization: Bearer <token>" \
  -H "Content-Type: application/json" \
  -d '{"modelName":"defect-detector-v2"}'

# Get inspection history
curl http://localhost:5000/api/v1/vision/history?limit=50 \
  -H "Authorization: Bearer <token>"

# List defect types and severity levels
curl http://localhost:5000/api/v1/vision/defect-types
curl http://localhost:5000/api/v1/vision/severity-levels
```

### AI — Natural Language Query API
```bash
# Execute NL query (plain English → SQL)
curl -X POST http://localhost:5000/api/v1/ai/nlquery/execute \
  -H "Authorization: Bearer <token>" \
  -H "Content-Type: application/json" \
  -d '{"query":"Show me all inspection lots with critical defects from plant 1000"}'

# Get query suggestions
curl "http://localhost:5000/api/v1/ai/nlquery/suggestions?q=stock" \
  -H "Authorization: Bearer <token>"

# List supported entity types
curl http://localhost:5000/api/v1/ai/nlquery/entity-types
```

### MRP — Extended
```bash
# Run MRP with multi-plant scope
curl -X POST "http://localhost:5000/api/v1/mrp/run-multi-plant?plantId={plantId}" \
  -H "Authorization: Bearer <token>"

# Run MRP with vendor lead-time integration
curl -X POST "http://localhost:5000/api/v1/mrp/run-with-vendor-lt" \
  -H "Authorization: Bearer <token>"

# Calculate capacity leveling
curl -X POST "http://localhost:5000/api/v1/mrp/capacity-leveling?start=2026-07-01&end=2026-07-14" \
  -H "Authorization: Bearer <token>"

# Get run history
curl "http://localhost:5000/api/v1/mrp/history?limit=10" \
  -H "Authorization: Bearer <token>"

# Get exception messages
curl "http://localhost:5000/api/v1/mrp/exceptions" \
  -H "Authorization: Bearer <token>"
```

### Workflow — Extended
```bash
# Validate workflow definition
curl -X POST http://localhost:5000/api/v1/workflow/{workflowId}/validate \
  -H "Authorization: Bearer <token>"

# Simulate workflow execution
curl -X POST http://localhost:5000/api/v1/workflow/{workflowId}/simulate \
  -H "Authorization: Bearer <token>" \
  -H "Content-Type: application/json" \
  -d '{"variables":{"amount":1500,"status":"approved"}}'

# Evaluate condition expression
curl -X POST http://localhost:5000/api/v1/workflow/condition/evaluate \
  -H "Authorization: Bearer <token>" \
  -H "Content-Type: application/json" \
  -d '{"expression":"amount > 1000 && status == \"approved\"","variables":{"amount":1500,"status":"approved"}}'

# Schedule timer node
curl -X POST http://localhost:5000/api/v1/workflow/{instanceId}/timer \
  -H "Authorization: Bearer <token>" \
  -H "Content-Type: application/json" \
  -d '{"delayMinutes":30,"action":"ESCALATE"}'
```

### BI & KPI
```bash
# List BI reports
curl http://localhost:5000/api/v1/bi/reports \
  -H "Authorization: Bearer <token>"

# Create BI report
curl -X POST http://localhost:5000/api/v1/bi/reports \
  -H "Authorization: Bearer <token>" \
  -H "Content-Type: application/json" \
  -d '{"reportName":"Monthly Revenue","category":"Sales","query":"SELECT ...","chartType":"bar"}'

# Execute report
curl http://localhost:5000/api/v1/bi/reports/{id}/run \
  -H "Authorization: Bearer <token>"

# Get available KPIs
curl http://localhost:5000/api/v1/bi/kpis \
  -H "Authorization: Bearer <token>"

# Calculate specific KPI
curl "http://localhost:5000/api/v1/bi/kpis/MONTHLY_REVENUE/calculate" \
  -H "Authorization: Bearer <token>"

# Create dashboard
curl -X POST http://localhost:5000/api/v1/bi/dashboards \
  -H "Authorization: Bearer <token>" \
  -H "Content-Type: application/json" \
  -d '{"name":"Executive Dashboard","category":"Sales","configJson":"{\"widgets\":[]}"}'
```

### Integration Queue
```bash
# Enqueue message
curl -X POST http://localhost:5000/api/v1/integration/queue/enqueue \
  -H "Authorization: Bearer <token>" \
  -H "Content-Type: application/json" \
  -d '{"messageType":"order.sync","payload":{"orderId":"SO-50001"},"targetSystem":"EXTERNAL_ERP"}'

# Process pending queue
curl -X POST http://localhost:5000/api/v1/integration/queue/process \
  -H "Authorization: Bearer <token>"

# View dead-letter queue
curl http://localhost:5000/api/v1/integration/queue/dead-letter \
  -H "Authorization: Bearer <token>"

# Requeue from dead-letter
curl -X POST http://localhost:5000/api/v1/integration/queue/requeue/{deadLetterId} \
  -H "Authorization: Bearer <token>"
```

### Plugins
```bash
# List plugins
curl http://localhost:5000/api/v1/plugins \
  -H "Authorization: Bearer <token>"

# Get plugin settings
curl http://localhost:5000/api/v1/plugins/{pluginId}/settings \
  -H "Authorization: Bearer <token>"

# Update plugin settings
curl -X POST http://localhost:5000/api/v1/plugins/{pluginId}/settings \
  -H "Authorization: Bearer <token>" \
  -H "Content-Type: application/json" \
  -d '{"api_key":"abc123","endpoint_url":"https://api.example.com"}'

# Get plugin permissions
curl http://localhost:5000/api/v1/plugins/{pluginId}/permissions \
  -H "Authorization: Bearer <token>"

# Hot-reload plugin
curl -X POST http://localhost:5000/api/v1/plugins/{pluginId}/reload \
  -H "Authorization: Bearer <token>"

# Get plugin status (memory, execution stats)
curl http://localhost:5000/api/v1/plugins/{pluginId}/status \
  -H "Authorization: Bearer <token>"
```

### Data Sync (v2.1.0)
```bash
# List all 51 syncable modules
curl http://localhost:5000/api/v1/data-sync/modules \
  -H "Authorization: Bearer <token>"

# Get entity metadata (dynamic via EF Core reflection)
curl http://localhost:5000/api/v1/data-sync/metadata/MM_MaterialMaster \
  -H "Authorization: Bearer <token>"

# Download .xlsx template (Instruction + Schema + Data sheets)
curl -o template.xlsx http://localhost:5000/api/v1/data-sync/template/MM_MaterialMaster \
  -H "Authorization: Bearer <token>"

# Upload and validate filled template
curl -X POST http://localhost:5000/api/v1/data-sync/upload/MM_MaterialMaster \
  -H "Authorization: Bearer <token>" \
  -F "file=@filled_template.xlsx"

# Execute transactional UPSERT sync
curl -X POST http://localhost:5000/api/v1/data-sync/sync \
  -H "Authorization: Bearer <token>" \
  -H "Content-Type: application/json" \
  -d '{"module":"MM_MaterialMaster","sessionToken":"<from-upload>","skipErrors":false}'
```

### Real-Time (SignalR)
```javascript
// Connect via JavaScript
const connection = new signalR.HubConnectionBuilder()
  .withUrl("/hubs/notifications", { accessTokenFactory: () => token })
  .build();

// Subscribe to workflow updates
connection.invoke("SubscribeWorkflow", workflowInstanceId);

// Listen for live updates
connection.on("WorkflowUpdate", (instanceId, status, message) => {
  console.log(`Workflow ${instanceId}: ${status} - ${message}`);
});
connection.on("MrpProgress", (percentage, message) => {
  updateProgressBar(percentage, message);
});
connection.on("DashboardRefresh", () => {
  refreshWidgets();
});
connection.on("Notification", (title, message) => {
  showToast(title, message);
});
```

---


## Integration Guide

### Webhooks
Register endpoints that receive real-time events:

| Event Type | Triggered By | Payload Includes |
|------------|-------------|------------------|
| `order.created` | Sales order creation | Order ID, customer, items, total |
| `order.approved` | Workflow approval step | Order ID, approver, timestamp |
| `material.received` | Goods receipt | Material code, quantity, PO |
| `invoice.posted` | Invoice posting | Invoice number, amount, due date |

Webhooks are dispatched via `POST` to the registered URL with HMAC signature in `X-Webhook-Secret` header.

### EDI Trading Partners
Trading-partner profiles and acknowledgments for EDIFACT/X12 interchange:
```bash
# Create a partner profile
curl -X POST http://localhost:5000/api/v1/integration/edi/partners \
  -H "Authorization: Bearer <token>" -H "Content-Type: application/json" \
  -d '{"partnerCode":"ACME01","partnerName":"ACME Trading","standard":"EDIFACT","version":"D96A","senderId":"YUKTIRA","receiverId":"ACME01"}'

# List partners
curl http://localhost:5000/api/v1/integration/edi/partners -H "Authorization: Bearer <token>"

# Convert a document to EDIFACT or X12
curl -X POST http://localhost:5000/api/v1/integration/edi/convert/EDIFACT/PO \
  -H "Authorization: Bearer <token>" -H "Content-Type: application/json" \
  -d '{"poNumber":"PO-9001","vendor":"ACME Trading","date":"2026-08-13"}'

# Parse an incoming interchange
curl -X POST http://localhost:5000/api/v1/integration/edi/parse/EDIFACT \
  -H "Authorization: Bearer <token>" -H "Content-Type: application/json" \
  -d '{"content":"UNA:+.? '\''\nUNB+UNOA:2+...'\''"}'

# Record / query acknowledgments
curl -X POST http://localhost:5000/api/v1/integration/edi/acknowledge \
  -H "Authorization: Bearer <token>" -H "Content-Type: application/json" \
  -d '{"partnerCode":"ACME01","ackCode":"Accepted","documentType":"ORDERS"}'
curl "http://localhost:5000/api/v1/integration/edi/acknowledgments?partnerCode=ACME01" \
  -H "Authorization: Bearer <token>"
```

### SuperUser Operations
Superuser-only administration endpoints (`/api/v1/superuser/*`):
- `POST unlock-document/{documentId}` — force-release blocked approval/workflow items
- `POST reset-password/{userId}` — issue a temporary password
- `POST impersonate/{userId}` — issue a scoped 30-min token as another user (audited)
- `GET audit-logs/summary` — total/suspicious/last-hour/by-module audit counts
- `POST tenants/{tenantId}/toggle-module/{moduleCode}` — enable/disable a module per tenant
- `GET module-states/{tenantId}` — current per-tenant module states

### Observability
- `GET /health` — liveness + database ping (JSON status) — anonymous in both apps
- `GET /metrics` — Prometheus HTTP metrics (request rate/duration/errors), scrape-ready for Grafana
- Logs: structured Serilog to console and `logs/api-.log` / `logs/web-.log` (daily rolling, 14 retained) with per-request TenantId/Path enrichment

### API Client Authentication
Third-party systems authenticate via client ID/secret:
```bash
curl -X POST http://localhost:5000/api/v1/integration/validate \
  -H "Content-Type: application/json" \
  -d '{"clientId":"client-1","clientSecret":"secret-1"}'
```
IP whitelisting is enforced per client — requests from non-whitelisted IPs are rejected.

### External System Integration Patterns
| Pattern | When to Use | Example |
|---------|-------------|---------|
| REST API | Synchronous, request-response | Fetch material data, post invoice |
| Webhook | Asynchronous event notification | Notify ERP when supplier ships goods |
| File Export | Bulk data exchange | Daily GL journal export via SFTP |
| Database Link | Direct table access (intranet only) | BI tools querying reporting views |

### Integration Queue
Outbound message queue with retry and dead-letter handling:
- `POST /api/v1/integration/queue/enqueue` — Enqueue a message
- `GET /api/v1/integration/queue/pending` — View pending messages
- `POST /api/v1/integration/queue/process` — Process pending (HTTP POST for webhook targets, log for others)
- `GET /api/v1/integration/queue/dead-letter` — View failed messages after max retries
- `POST /api/v1/integration/queue/requeue/{id}` — Requeue from dead-letter

### API Throttling
Built-in middleware (registered in `Program.cs`) limits requests to **100/min per client IP**. Returns `429 Too Many Requests` with `X-RateLimit-*` headers when exceeded.

### EDI / B2B Connectors
- Real EDIFACT D96A + X12 4010 converters via `IEdiService` (`POST /api/v1/integration/edi/convert/edifact|/x12`, `POST /api/v1/integration/edi/parse/edifact|/x12`)
- Trading partner profile management (planned)
- Automated acknowledgment processing (planned)

---

